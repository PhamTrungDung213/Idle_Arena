using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AIArena.Chat;
using AIArena.Data;
using UnityEngine;

namespace AIArena.AI.Intent
{
    public readonly struct KnownAiSlot
    {
        public readonly int AiId;
        public readonly string DisplayName;
        public readonly bool IsAlive;

        public KnownAiSlot(int aiId, string displayName, bool isAlive)
        {
            AiId = aiId;
            DisplayName = displayName ?? string.Empty;
            IsAlive = isAlive;
        }
    }

    /// <summary>
    /// Fault-tolerant JSON extractor, schema validator, and sanitizer for LLM/RuleBased StrategicIntent outputs.
    /// Never throws; strips code fences and Gemini thought blocks; clamps all numbers; resolves Vietnamese names
    /// case/diacritic-insensitively; drops unknown, self, or eliminated targets.
    /// </summary>
    public static class IntentValidator
    {
        private static readonly HashSet<string> ValidTriggers = new(StringComparer.OrdinalIgnoreCase)
        {
            "never", "opportunistic", "when_enemy_low", "when_2_left"
        };

        public static StrategicIntent ParseAndValidate(
            string rawText,
            int selfAiId,
            IReadOnlyList<KnownAiSlot> knownAis,
            IntentConfigSO config = null,
            IntentSource source = IntentSource.Llm)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return null;

            string json = ExtractFirstJsonObject(rawText);
            if (string.IsNullOrEmpty(json)) return null;

            StrategicIntent parsed;
            try
            {
                parsed = JsonUtility.FromJson<StrategicIntent>(json);
            }
            catch
            {
                return null;
            }

            if (parsed == null) return null;
            return SanitizeInPlace(parsed, selfAiId, knownAis, config, source);
        }

        public static StrategicIntent SanitizeInPlace(
            StrategicIntent intent,
            int selfAiId,
            IReadOnlyList<KnownAiSlot> knownAis,
            IntentConfigSO config = null,
            IntentSource source = IntentSource.RuleBased)
        {
            if (intent == null) return null;

            int maxTargets = config != null ? Mathf.Clamp(config.MaxTargetEntries, 1, 3) : 3;
            int maxPub = config != null ? Mathf.Max(20, config.MaxPublicLineChars) : 120;
            int maxThought = config != null ? Mathf.Max(20, config.MaxInnerThoughtChars) : 160;
            int maxPlan = config != null ? Mathf.Max(20, config.MaxPlanSummaryChars) : 80;

            intent.version = 1;
            intent.Source = source;
            intent.DecayFactor = 1.0f;
            intent.aggression = SanitizeRange(intent.aggression, 0f, 1f, 0.5f);
            intent.caution = SanitizeRange(intent.caution, 0f, 1f, 0.5f);
            intent.greed = SanitizeRange(intent.greed, 0f, 1f, 0.5f);

            // Sanitize targets (alive opponents only, no self, no duplicates, <= maxTargets)
            var cleanTargets = new List<IntentTargetEntry>(maxTargets);
            var seenTargets = new HashSet<int>();
            if (intent.targets != null)
            {
                for (int i = 0; i < intent.targets.Count && cleanTargets.Count < maxTargets; i++)
                {
                    var t = intent.targets[i];
                    if (t == null) continue;
                    int resolvedId = ResolveAliveOpponentId(t.name, t.targetAiId, selfAiId, knownAis, out string canonicalName);
                    if (resolvedId < 0 || !seenTargets.Add(resolvedId)) continue;

                    cleanTargets.Add(new IntentTargetEntry
                    {
                        name = canonicalName,
                        targetAiId = resolvedId,
                        priority = SanitizeRange(t.priority, -1f, 1f, 0f)
                    });
                }
            }
            intent.targets = cleanTargets;

            // Sanitize temporary trust deltas (alive opponents only, no self, clamped [-0.5, 0.5])
            var cleanTrust = new List<IntentTrustEntry>(3);
            var seenTrust = new HashSet<int>();
            if (intent.trust != null)
            {
                for (int i = 0; i < intent.trust.Count && cleanTrust.Count < 3; i++)
                {
                    var tr = intent.trust[i];
                    if (tr == null) continue;
                    int resolvedId = ResolveAliveOpponentId(tr.name, tr.targetAiId, selfAiId, knownAis, out string canonicalName);
                    if (resolvedId < 0 || !seenTrust.Add(resolvedId)) continue;

                    cleanTrust.Add(new IntentTrustEntry
                    {
                        name = canonicalName,
                        targetAiId = resolvedId,
                        delta = SanitizeRange(tr.delta, -0.5f, 0.5f, 0f)
                    });
                }
            }
            intent.trust = cleanTrust;

            // Sanitize strings: strip control chars, cap lengths, never allow silence/empty to leak
            intent.public_line = CleanText(intent.public_line, maxPub);
            if (AIMindPromptHelper.IsSilenceMarker(intent.public_line)) intent.public_line = string.Empty;
            intent.inner_thought = CleanText(intent.inner_thought, maxThought);
            intent.plan_summary = CleanText(intent.plan_summary, maxPlan);

            // Validate forward-compatible optional diplomacy block (used in Part 2, safely ignored in Part 1)
            if (intent.diplomacy != null)
            {
                var cleanProps = new List<IntentDiplomacyProposal>(2);
                var seenPropTargets = new HashSet<int>();
                if (intent.diplomacy.propose != null)
                {
                    for (int i = 0; i < intent.diplomacy.propose.Count && cleanProps.Count < 2; i++)
                    {
                        var p = intent.diplomacy.propose[i];
                        if (p == null) continue;
                        int rid = ResolveAliveOpponentId(p.to, p.targetAiId, selfAiId, knownAis, out string canon);
                        if (rid < 0 || !seenPropTargets.Add(rid)) continue;
                        string normType = NormalizePactType(p.type);
                        if (string.IsNullOrEmpty(normType)) continue;

                        cleanProps.Add(new IntentDiplomacyProposal
                        {
                            to = canon,
                            type = normType,
                            targetAiId = rid
                        });
                    }
                }
                intent.diplomacy.propose = cleanProps;

                if (intent.diplomacy.betray_plan != null)
                {
                    var bp = intent.diplomacy.betray_plan;
                    int bid = ResolveAliveOpponentId(bp.target, bp.targetAiId, selfAiId, knownAis, out string canonTarget);
                    string trig = bp.trigger != null ? bp.trigger.Trim().ToLowerInvariant() : "never";
                    if (bid < 0 || !ValidTriggers.Contains(trig))
                    {
                        intent.diplomacy.betray_plan = null;
                    }
                    else
                    {
                        intent.diplomacy.betray_plan = new IntentBetrayPlan
                        {
                            target = canonTarget,
                            targetAiId = bid,
                            trigger = trig
                        };
                    }
                }
            }

            return intent;
        }

        /// <summary>
        /// Extracts the first balanced top-level JSON object { ... } from raw LLM output,
        /// stripping markdown code fences and any Gemini thought wrapper if present.
        /// </summary>
        public static string ExtractFirstJsonObject(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            string cleaned = raw.Trim();
            // If raw looks like a full Gemini candidates wrapper containing thought parts, extract non-thought text first
            if (cleaned.Contains("\"candidates\"") && cleaned.Contains("\"parts\""))
            {
                string extracted = ExternalApiKeyDialogueProvider.ExtractGeminiResponseText(cleaned);
                if (!string.IsNullOrWhiteSpace(extracted)) cleaned = extracted.Trim();
            }

            // Strip markdown code fences (```json ... ```)
            int fenceStart = cleaned.IndexOf("```", StringComparison.Ordinal);
            if (fenceStart >= 0)
            {
                int lineEnd = cleaned.IndexOf('\n', fenceStart);
                if (lineEnd > fenceStart)
                {
                    int fenceEnd = cleaned.IndexOf("```", lineEnd, StringComparison.Ordinal);
                    cleaned = fenceEnd > lineEnd
                        ? cleaned.Substring(lineEnd + 1, fenceEnd - lineEnd - 1).Trim()
                        : cleaned.Substring(lineEnd + 1).Trim();
                }
            }

            int search = 0;
            while (search < cleaned.Length)
            {
                int start = cleaned.IndexOf('{', search);
                if (start < 0) return null;

                int depth = 0;
                bool inString = false;
                bool escaped = false;
                int end = -1;
                for (int i = start; i < cleaned.Length; i++)
                {
                    char c = cleaned[i];
                    if (escaped) { escaped = false; continue; }
                    if (c == '\\' && inString) { escaped = true; continue; }
                    if (c == '"') { inString = !inString; continue; }
                    if (inString) continue;

                    if (c == '{') depth++;
                    else if (c == '}')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            end = i;
                            break;
                        }
                    }
                }

                if (end < 0) return null;
                string candidate = cleaned.Substring(start, end - start + 1);
                bool looksLikeThoughtPart =
                    (candidate.IndexOf("\"thought\":true", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     candidate.IndexOf("\"thought\": true", StringComparison.OrdinalIgnoreCase) >= 0) &&
                    candidate.IndexOf("\"targets\"", StringComparison.OrdinalIgnoreCase) < 0 &&
                    candidate.IndexOf("\"aggression\"", StringComparison.OrdinalIgnoreCase) < 0;

                if (!looksLikeThoughtPart)
                {
                    return candidate;
                }

                search = end + 1;
            }

            return null;
        }

        private static float SanitizeRange(float v, float min, float max, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return Mathf.Clamp(0f, min, max);
            return Mathf.Clamp(v, min, max);
        }

        private static string NormalizePactType(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string t = RemoveDiacritics(raw.Trim()).ToLowerInvariant();
            if (t == "alliance" || t == "lien minh" || t == "lienminh") return "Alliance";
            if (t == "ceasefire" || t == "dinh chien" || t == "dinhchien") return "Ceasefire";
            return string.Empty;
        }

        private static int ResolveAliveOpponentId(
            string rawName, int preResolvedId, int selfAiId, IReadOnlyList<KnownAiSlot> knownAis, out string canonicalName)
        {
            canonicalName = string.Empty;
            if (knownAis == null) return -1;

            if (preResolvedId >= 0 && preResolvedId != selfAiId)
            {
                for (int i = 0; i < knownAis.Count; i++)
                {
                    if (knownAis[i].AiId == preResolvedId)
                    {
                        if (!knownAis[i].IsAlive) return -1;
                        canonicalName = knownAis[i].DisplayName;
                        return knownAis[i].AiId;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(rawName)) return -1;
            string normInput = RemoveDiacritics(rawName.Trim()).ToLowerInvariant();
            if (string.IsNullOrEmpty(normInput)) return -1;

            for (int i = 0; i < knownAis.Count; i++)
            {
                var k = knownAis[i];
                if (k.AiId == selfAiId || !k.IsAlive) continue;
                string normKnown = RemoveDiacritics(k.DisplayName.Trim()).ToLowerInvariant();
                if (normInput == normKnown)
                {
                    canonicalName = k.DisplayName;
                    return k.AiId;
                }
            }

            return -1;
        }

        public static string RemoveDiacritics(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string normalized = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                if (c == 'đ') { sb.Append('d'); continue; }
                if (c == 'Đ') { sb.Append('D'); continue; }
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static string CleanText(string raw, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var sb = new StringBuilder(Math.Min(raw.Length, maxLen + 4));
            bool prevSpace = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c < 32 || c == 127)
                {
                    if (!prevSpace && sb.Length > 0) { sb.Append(' '); prevSpace = true; }
                    continue;
                }
                if (c == ' ')
                {
                    if (!prevSpace && sb.Length > 0) { sb.Append(' '); prevSpace = true; }
                }
                else
                {
                    sb.Append(c);
                    prevSpace = false;
                }
            }

            string s = sb.ToString().Trim();
            if (s.Length > maxLen)
            {
                s = s.Substring(0, maxLen).TrimEnd();
            }
            return s;
        }
    }
}
