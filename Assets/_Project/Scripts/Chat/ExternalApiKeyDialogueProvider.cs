using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AIArena.Data;
using UnityEngine;
using UnityEngine.Networking;

namespace AIArena.Chat
{
    /// <summary>
    /// Stateless External API Key provider supporting Google Gemini, OpenAI, and Custom OpenAI-Compatible endpoints
    /// (Groq, OpenRouter, DeepSeek, etc.). Includes a strict call-rate limiter to protect user quota during 2x/5x
    /// idle runs, never logs API keys, and falls back smoothly to Offline on error/timeout.
    /// </summary>
    public sealed class ExternalApiKeyDialogueProvider : IAIDialogueProvider
    {
        private readonly IAIDialogueProvider _fallback;

        private ExternalApiPreset _preset = ExternalApiPreset.GoogleGemini;
        private string _endpointUrl = UserSettingsData.GetDefaultExternalUrl(ExternalApiPreset.GoogleGemini);
        private string _modelName = UserSettingsData.GetDefaultExternalModel(ExternalApiPreset.GoogleGemini);
        private string _apiKey = string.Empty;
        private float _timeoutSeconds = 10f;
        private float _temperature = 0.85f;
        private float _minIntervalSeconds = 6f;
        private bool _fallbackOnError = true;

        private DateTime _lastExternalCallUtc = DateTime.MinValue;

        public string ProviderName => $"API ngoài ({_modelName})";

        public ExternalApiKeyDialogueProvider(IAIDialogueProvider fallback)
        {
            _fallback = fallback;
        }

        public void Configure(
            ExternalApiPreset preset,
            string endpointUrl,
            string modelName,
            string apiKey,
            float timeoutSeconds,
            float temperature,
            float minIntervalSeconds,
            bool fallbackOnError)
        {
            _preset = preset;
            _endpointUrl = string.IsNullOrWhiteSpace(endpointUrl)
                ? UserSettingsData.GetDefaultExternalUrl(preset)
                : endpointUrl.Trim();
            _modelName = string.IsNullOrWhiteSpace(modelName)
                ? UserSettingsData.GetDefaultExternalModel(preset)
                : modelName.Trim();
            _apiKey = apiKey != null ? apiKey.Trim() : string.Empty;
            _timeoutSeconds = Mathf.Clamp(timeoutSeconds, 3f, 25f);
            _temperature = Mathf.Clamp(temperature, 0.1f, 1.4f);
            _minIntervalSeconds = Mathf.Clamp(minIntervalSeconds, 2f, 30f);
            _fallbackOnError = fallbackOnError;
        }

        public bool CanSendNow => !string.IsNullOrWhiteSpace(_apiKey) && !IsWithinRateLimitCooldown(DateTime.UtcNow);

        public bool IsWithinRateLimitCooldown(DateTime nowUtc)
        {
            return (nowUtc - _lastExternalCallUtc).TotalSeconds < _minIntervalSeconds;
        }

        public void MarkExternalCall(DateTime nowUtc)
        {
            _lastExternalCallUtc = nowUtc;
        }

        public async Task<string> CompleteRawPromptAsync(string prompt, float timeoutSec, float temp, int maxTokens, CancellationToken ct)
        {
            if (!CanSendNow || ct.IsCancellationRequested) return null;
            MarkExternalCall(DateTime.UtcNow);

            float effTimeout = Mathf.Clamp(timeoutSec > 0f ? timeoutSec : _timeoutSeconds, 2f, 25f);
            float effTemp = Mathf.Clamp(temp > 0f ? temp : _temperature, 0.1f, 1.4f);

            try
            {
                return await SendPromptAsync(_preset, _endpointUrl, _modelName, _apiKey, prompt, effTimeout, effTemp, maxTokens, ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                string safeMsg = SanitizeError(ex.Message, _apiKey);
                UnityEngine.Debug.LogWarning($"[ExternalApiProvider] StrategicIntent fallback: {safeMsg}");
                return null;
            }
        }

        public async Task<DialogueTurnResult> GenerateTurnAsync(DialogueContext ctx)
        {
            // Never attempt network calls with an empty API key or inside rate-limit cooldown
            if (string.IsNullOrWhiteSpace(_apiKey) || IsWithinRateLimitCooldown(DateTime.UtcNow))
            {
                return _fallback != null
                    ? await _fallback.GenerateTurnAsync(ctx)
                    : new DialogueTurnResult { ChoseSilence = true };
            }

            MarkExternalCall(DateTime.UtcNow);

            try
            {
                string prompt = AIMindPromptHelper.BuildDualChannelPrompt(ctx);
                string raw = await SendPromptAsync(_preset, _endpointUrl, _modelName, _apiKey, prompt, _timeoutSeconds, _temperature, maxTokens: 320);
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    var parsed = AIMindPromptHelper.ParseDualChannelResponse(raw, ctx.AllowSilence, ctx.ThoughtOnly);
                    if (!string.IsNullOrWhiteSpace(parsed.InnerThought) || !string.IsNullOrWhiteSpace(parsed.SpokenLine))
                    {
                        return parsed;
                    }
                }
            }
            catch (Exception ex)
            {
                // Security: sanitize message so API key can never leak into Unity logs
                string safeMsg = SanitizeError(ex.Message, _apiKey);
                UnityEngine.Debug.LogWarning($"[ExternalApiProvider] Fallback triggered: {safeMsg}");
            }

            if (_fallbackOnError && _fallback != null)
            {
                return await _fallback.GenerateTurnAsync(ctx);
            }

            return new DialogueTurnResult { ChoseSilence = true };
        }

        public async Task<string> GenerateLineAsync(DialogueContext ctx)
        {
            var turn = await GenerateTurnAsync(ctx);
            return turn.ChoseSilence ? string.Empty : turn.SpokenLine;
        }

        public static async Task<ProviderConnectionTestResult> TestConnectionAsync(
            ExternalApiPreset preset, string endpointUrl, string modelName, string apiKey, float timeoutSeconds)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return new ProviderConnectionTestResult
                {
                    Success = false,
                    LatencyMs = 0,
                    Message = "Chưa nhập khóa API."
                };
            }

            string url = string.IsNullOrWhiteSpace(endpointUrl) ? UserSettingsData.GetDefaultExternalUrl(preset) : endpointUrl.Trim();
            string model = string.IsNullOrWhiteSpace(modelName) ? UserSettingsData.GetDefaultExternalModel(preset) : modelName.Trim();
            var sw = Stopwatch.StartNew();

            try
            {
                string reply = await SendPromptAsync(preset, url, model, apiKey.Trim(), "Trả lời ngắn đúng 2 từ: Sẵn sàng.", Mathf.Clamp(timeoutSeconds, 3f, 15f), 0.2f, maxTokens: 256);
                sw.Stop();
                if (!string.IsNullOrWhiteSpace(reply))
                {
                    return new ProviderConnectionTestResult
                    {
                        Success = true,
                        LatencyMs = sw.ElapsedMilliseconds,
                        Message = $"Kết nối API thành công ({sw.ElapsedMilliseconds}ms)"
                    };
                }
                return new ProviderConnectionTestResult
                {
                    Success = false,
                    LatencyMs = sw.ElapsedMilliseconds,
                    Message = "API phản hồi rỗng — kiểm tra lại tên model."
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                string msg = SanitizeError(ex.Message, apiKey);
                string friendly = msg.Contains("401") || msg.Contains("403")
                    ? "Khóa API không hợp lệ hoặc không có quyền truy cập."
                    : (msg.Contains("429")
                        ? "API đang vượt giới hạn tần suất / hết hạn mức (HTTP 429)."
                        : (msg.Contains("404")
                            ? $"Không tìm thấy model '{model}' (thử 'gemini-flash-lite-latest')."
                            : "Không kết nối được tới API — kiểm tra mạng & địa chỉ Endpoint."));

                return new ProviderConnectionTestResult
                {
                    Success = false,
                    LatencyMs = sw.ElapsedMilliseconds,
                    Message = friendly
                };
            }
        }

        public static string SanitizeError(string message, string apiKey)
        {
            if (string.IsNullOrEmpty(message)) return "Unknown error";
            if (!string.IsNullOrEmpty(apiKey) && apiKey.Length >= 4)
            {
                return message.Replace(apiKey, "***");
            }
            return message;
        }

        private static async Task<string> SendPromptAsync(
            ExternalApiPreset preset, string endpointUrl, string model, string apiKey,
            string prompt, float timeoutSec, float temp, int maxTokens, CancellationToken ct = default)
        {
            string resolvedUrl = endpointUrl.Replace("{model}", model);
            string tempStr = temp.ToString("0.00", CultureInfo.InvariantCulture);

            string payload;
            if (preset == ExternalApiPreset.GoogleGemini)
            {
                payload = $"{{\"contents\":[{{\"parts\":[{{\"text\":\"{AIMindPromptHelper.EscapeJson(prompt)}\"}}]}}],\"generationConfig\":{{\"temperature\":{tempStr},\"maxOutputTokens\":{maxTokens}}}}}";
            }
            else
            {
                payload = $"{{\"model\":\"{AIMindPromptHelper.EscapeJson(model)}\",\"temperature\":{tempStr},\"max_tokens\":{maxTokens},\"messages\":[{{\"role\":\"user\",\"content\":\"{AIMindPromptHelper.EscapeJson(prompt)}\"}}]}}";
            }

            using var req = new UnityWebRequest(resolvedUrl, "POST");
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            if (preset == ExternalApiPreset.GoogleGemini)
            {
                req.SetRequestHeader("x-goog-api-key", apiKey);
            }
            else
            {
                req.SetRequestHeader("Authorization", $"Bearer {apiKey}");
            }
            req.timeout = Mathf.Max(2, Mathf.CeilToInt(timeoutSec));

            var op = req.SendWebRequest();
            while (!op.isDone)
            {
                if (ct.IsCancellationRequested)
                {
                    req.Abort();
                    ct.ThrowIfCancellationRequested();
                }
                await Task.Yield();
            }

            if (req.result != UnityWebRequest.Result.Success)
            {
                throw new InvalidOperationException($"HTTP {req.responseCode}: {SanitizeError(req.error, apiKey)}");
            }

            string body = req.downloadHandler.text;
            return preset == ExternalApiPreset.GoogleGemini
                ? ExtractGeminiResponseText(body)
                : AIMindPromptHelper.ExtractJsonStringField(body, "content");
        }

        /// <summary>
        /// Extracts the final non-thought 'text' field from Gemini responses so Gemini 2.5 / 3.x thinking models
        /// never leak internal reasoning or truncate JSON-inside-text when 'thought: true' precedes the actual reply.
        /// </summary>
        public static string ExtractGeminiResponseText(string json)
        {
            if (string.IsNullOrEmpty(json)) return string.Empty;
            string lastNonThought = string.Empty;
            string firstAny = string.Empty;

            int searchPos = 0;
            while (searchPos < json.Length)
            {
                int keyIdx = json.IndexOf("\"text\"", searchPos, StringComparison.Ordinal);
                if (keyIdx < 0) break;

                // Walk backward to the enclosing part '{' outside strings, then scan forward respecting JSON strings/escapes
                int objStart = FindEnclosingObjectStart(json, keyIdx);
                int objEnd = objStart >= 0 ? FindMatchingBraceEnd(json, objStart) : -1;
                string partSlice = (objStart >= 0 && objEnd > keyIdx)
                    ? json.Substring(objStart, objEnd - objStart + 1)
                    : json.Substring(keyIdx);

                string extracted = AIMindPromptHelper.ExtractJsonStringField(partSlice, "text");
                if (!string.IsNullOrWhiteSpace(extracted))
                {
                    if (string.IsNullOrEmpty(firstAny)) firstAny = extracted;
                    bool isThought = partSlice.IndexOf("\"thought\":true", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     partSlice.IndexOf("\"thought\": true", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isThought)
                    {
                        lastNonThought = extracted;
                    }
                }

                searchPos = (objEnd > keyIdx) ? objEnd + 1 : keyIdx + 6;
            }

            return !string.IsNullOrEmpty(lastNonThought) ? lastNonThought : firstAny;
        }

        private static int FindEnclosingObjectStart(string json, int keyIdx)
        {
            var stack = new System.Collections.Generic.List<int>(8);
            bool inStr = false;
            for (int i = 0; i < keyIdx; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') stack.Add(i);
                else if (c == '}' && stack.Count > 0) stack.RemoveAt(stack.Count - 1);
            }
            return stack.Count > 0 ? stack[stack.Count - 1] : -1;
        }

        private static int FindMatchingBraceEnd(string json, int openIdx)
        {
            int depth = 0;
            bool inStr = false;
            for (int i = openIdx; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }
    }
}
