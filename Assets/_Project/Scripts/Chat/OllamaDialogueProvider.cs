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
    /// Stateless Local Model provider supporting BOTH Ollama (/api/generate) and
    /// OpenAI-Compatible localhost servers (LM Studio, llama.cpp, vLLM -> /v1/chat/completions).
    /// Runs completely off the main thread via async UnityWebRequest, with clean Offline fallback.
    /// </summary>
    public sealed class OllamaDialogueProvider : IAIDialogueProvider
    {
        private readonly OllamaConfig _config;
        private readonly IAIDialogueProvider _fallback;

        private LocalModelProtocol _protocol = LocalModelProtocol.Ollama;
        private string _overrideUrl;
        private string _overrideModel;
        private float _timeoutSeconds = 8f;
        private float _temperature = 0.85f;
        private bool _fallbackOnError = true;

        public string ProviderName => _protocol == LocalModelProtocol.OpenAICompatible
            ? $"Trên máy OpenAI ({ActiveModel})"
            : $"Trên máy Ollama ({ActiveModel})";

        public string ActiveUrl => !string.IsNullOrWhiteSpace(_overrideUrl)
            ? _overrideUrl.Trim()
            : (_config != null && !string.IsNullOrWhiteSpace(_config.EndpointUrl)
                ? _config.EndpointUrl
                : UserSettingsData.GetDefaultLocalUrl(_protocol));

        public string ActiveModel => !string.IsNullOrWhiteSpace(_overrideModel)
            ? _overrideModel.Trim()
            : (_config != null && !string.IsNullOrWhiteSpace(_config.ModelName) ? _config.ModelName : "qwen2.5:3b");

        public OllamaDialogueProvider(OllamaConfig config, IAIDialogueProvider fallback)
        {
            _config = config;
            _fallback = fallback;
            if (config != null)
            {
                _timeoutSeconds = Mathf.Clamp(config.RequestTimeoutSeconds, 3f, 25f);
                _temperature = Mathf.Clamp(config.Temperature, 0.1f, 1.4f);
            }
        }

        public void SetOverrides(string url, string model)
        {
            _overrideUrl = url;
            _overrideModel = model;
        }

        public void Configure(
            LocalModelProtocol protocol,
            string url,
            string model,
            float timeoutSeconds,
            float temperature,
            bool fallbackOnError)
        {
            _protocol = protocol;
            _overrideUrl = url;
            _overrideModel = model;
            _timeoutSeconds = Mathf.Clamp(timeoutSeconds, 3f, 25f);
            _temperature = Mathf.Clamp(temperature, 0.1f, 1.4f);
            _fallbackOnError = fallbackOnError;
        }

        public async Task<string> CompleteRawPromptAsync(string prompt, float timeoutSec, float temp, int maxTokens, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return null;
            float effTimeout = Mathf.Clamp(timeoutSec > 0f ? timeoutSec : _timeoutSeconds, 2f, 25f);
            float effTemp = Mathf.Clamp(temp > 0f ? temp : _temperature, 0.1f, 1.4f);

            try
            {
                return await SendPromptAsync(ActiveUrl, ActiveModel, _protocol, prompt, effTimeout, effTemp, maxTokens, ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[LocalModelProvider] StrategicIntent fallback: {ex.Message}");
                return null;
            }
        }

        public async Task<DialogueTurnResult> GenerateTurnAsync(DialogueContext ctx)
        {
            try
            {
                string prompt = AIMindPromptHelper.BuildDualChannelPrompt(ctx);
                string raw = await SendPromptAsync(ActiveUrl, ActiveModel, _protocol, prompt, _timeoutSeconds, _temperature, maxTokens: 96);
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
                UnityEngine.Debug.LogWarning($"[LocalModelProvider] Request fallback triggered: {ex.Message}");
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
            LocalModelProtocol protocol, string url, string model, float timeoutSeconds)
        {
            string targetUrl = string.IsNullOrWhiteSpace(url) ? UserSettingsData.GetDefaultLocalUrl(protocol) : url.Trim();
            string targetModel = string.IsNullOrWhiteSpace(model) ? "qwen2.5:3b" : model.Trim();
            var sw = Stopwatch.StartNew();

            try
            {
                string ping = await SendPromptAsync(targetUrl, targetModel, protocol, "Trả lời ngắn đúng 2 từ: Sẵn sàng.", Mathf.Clamp(timeoutSeconds, 3f, 15f), 0.2f, maxTokens: 16);
                sw.Stop();
                if (!string.IsNullOrWhiteSpace(ping))
                {
                    return new ProviderConnectionTestResult
                    {
                        Success = true,
                        LatencyMs = sw.ElapsedMilliseconds,
                        Message = $"Kết nối thành công ({sw.ElapsedMilliseconds}ms)"
                    };
                }
                return new ProviderConnectionTestResult
                {
                    Success = false,
                    LatencyMs = sw.ElapsedMilliseconds,
                    Message = "Phản hồi rỗng — kiểm tra lại tên model hoặc chuẩn kết nối."
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                string hint = ex.Message.Contains("404")
                    ? $"Không tìm thấy model '{targetModel}' hoặc sai đường dẫn URL."
                    : "Chưa kết nối được — hãy kiểm tra phần mềm AI cục bộ đã mở chưa.";
                return new ProviderConnectionTestResult
                {
                    Success = false,
                    LatencyMs = sw.ElapsedMilliseconds,
                    Message = hint
                };
            }
        }

        private static async Task<string> SendPromptAsync(
            string url, string model, LocalModelProtocol protocol,
            string prompt, float timeoutSec, float temp, int maxTokens, CancellationToken ct = default)
        {
            string tempStr = temp.ToString("0.00", CultureInfo.InvariantCulture);
            string payload = protocol == LocalModelProtocol.OpenAICompatible
                ? $"{{\"model\":\"{AIMindPromptHelper.EscapeJson(model)}\",\"temperature\":{tempStr},\"max_tokens\":{maxTokens},\"messages\":[{{\"role\":\"user\",\"content\":\"{AIMindPromptHelper.EscapeJson(prompt)}\"}}]}}"
                : $"{{\"model\":\"{AIMindPromptHelper.EscapeJson(model)}\",\"prompt\":\"{AIMindPromptHelper.EscapeJson(prompt)}\",\"stream\":false,\"options\":{{\"temperature\":{tempStr},\"num_predict\":{maxTokens}}}}}";

            using var req = new UnityWebRequest(url, "POST");
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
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
                throw new InvalidOperationException($"HTTP {req.responseCode}: {req.error}");
            }

            string body = req.downloadHandler.text;
            return protocol == LocalModelProtocol.OpenAICompatible
                ? AIMindPromptHelper.ExtractJsonStringField(body, "content")
                : AIMindPromptHelper.ExtractJsonStringField(body, "response");
        }
    }
}
