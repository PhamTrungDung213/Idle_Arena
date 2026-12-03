using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AIArena.AI.Intent
{
    /// <summary>
    /// Requests a structured StrategicIntent JSON from the active Local/External LLM provider asynchronously,
    /// enforcing strict timeout, cancellation, and zero-exception fallback to RuleBasedIntentProvider.
    /// </summary>
    public sealed class LlmIntentProvider : IIntentProvider
    {
        private readonly IRawLlmCompleter _completer;
        private readonly RuleBasedIntentProvider _fallback;

        public LlmIntentProvider(IRawLlmCompleter completer, RuleBasedIntentProvider fallback)
        {
            _completer = completer;
            _fallback = fallback ?? new RuleBasedIntentProvider();
        }

        public async Task<StrategicIntent> RequestIntentAsync(AIAgent agent, IntentContext ctx, CancellationToken ct)
        {
            if (agent == null || ctx == null) return StrategicIntent.CreateNeutral();

            // Always fall back immediately when Offline or LLM is unavailable / throttled
            if (_completer == null || !_completer.IsLlmAvailable || ct.IsCancellationRequested)
            {
                return _fallback.BuildDeterministicIntent(agent, ctx);
            }

            float timeoutSec = ctx.Config != null ? Mathf.Clamp(ctx.Config.IntentTimeoutSeconds, 2f, 20f) : 8f;
            float temp = ctx.Config != null ? Mathf.Clamp(ctx.Config.LlmTemperature, 0.1f, 1.2f) : 0.7f;
            int maxTokens = ctx.Config != null ? Mathf.Clamp(ctx.Config.LlmMaxOutputTokens, 128, 512) : 320;

            string prompt = IntentPromptBuilder.BuildPrompt(agent, ctx);
            var sw = Stopwatch.StartNew();

            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

                Task<string> llmTask = _completer.CompleteRawPromptAsync(prompt, timeoutSec, temp, maxTokens, timeoutCts.Token);
                Task delayTask = Task.Delay(TimeSpan.FromSeconds(timeoutSec), timeoutCts.Token);
                Task finished = await Task.WhenAny(llmTask, delayTask);

                if (ct.IsCancellationRequested)
                {
                    return _fallback.BuildDeterministicIntent(agent, ctx);
                }

                if (finished == llmTask && !llmTask.IsFaulted && !llmTask.IsCanceled)
                {
                    string raw = await llmTask;
                    sw.Stop();

                    StrategicIntent validated = IntentValidator.ParseAndValidate(
                        raw, agent.AiId, ctx.KnownSlots, ctx.Config, IntentSource.Llm);
                    if (validated != null)
                    {
                        validated.LatencyMs = (int)sw.ElapsedMilliseconds;
                        validated.RoundNumber = ctx.RoundNumber;
                        return validated;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Clean cancellation on hot-swap or timeout -> fall through to rule-based fallback
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[LlmIntentProvider] Fallback to RuleBased for {agent.DisplayName}: {ex.Message}");
            }

            sw.Stop();
            var fb = _fallback.BuildDeterministicIntent(agent, ctx);
            fb.LatencyMs = (int)sw.ElapsedMilliseconds;
            return fb;
        }
    }
}
