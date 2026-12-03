using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIArena.AI
{
    /// <summary>
    /// Tier 3 Local Contextual Memory Retriever (Mini-RAG, 0% VRAM, <1ms).
    /// Queries Short-Term EpisodicMemories + Immortal CoreMilestones + EraSummaries + Tier 1 Salient Chronicle
    /// to assemble a constant-size (~4 line) memory bundle tailored to the current rival, weapon, or class.
    /// Keeps prompt tokens fixed (~320 tokens) even after 10,000+ Sections!
    /// </summary>
    public static class LocalMemoryRetriever
    {
        public static string[] RetrieveRelevantMemories(
            AiPersistentProfile profile,
            AIChronicleStore chronicle,
            int currentSection,
            int targetAiId,
            string targetName,
            string subjectName,
            int maxResults = 4)
        {
            if (profile == null || maxResults <= 0) return Array.Empty<string>();

            var picked = new List<string>(maxResults);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Always include up to 2 freshest recent episodic memories for immediate continuity
            if (profile.EpisodicMemories != null && profile.EpisodicMemories.Count > 0)
            {
                int taken = 0;
                for (int i = profile.EpisodicMemories.Count - 1; i >= 0 && taken < 2 && picked.Count < maxResults; i--)
                {
                    string s = profile.EpisodicMemories[i].Summary;
                    if (!string.IsNullOrWhiteSpace(s) && seen.Add(s))
                    {
                        picked.Add(s);
                        taken++;
                    }
                }
            }

            // 2. Score all Immortal CoreMilestones + Tier 1 Lifetime Salient Chronicle entries for exact contextual match!
            string bestAncientOrCore = null;
            float bestScore = float.MinValue;

            if (profile.CoreMilestones != null)
            {
                for (int i = 0; i < profile.CoreMilestones.Count; i++)
                {
                    var m = profile.CoreMilestones[i];
                    if (string.IsNullOrWhiteSpace(m.Summary) || seen.Contains(m.Summary)) continue;
                    float score = ScoreCandidate(
                        m.SectionNumber, m.OtherAiId, m.OtherName, m.SubjectName, m.EmotionalWeight,
                        currentSection, targetAiId, targetName, subjectName) + 1.2f; // Core milestone bonus
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestAncientOrCore = m.Summary;
                    }
                }
            }

            if (chronicle != null)
            {
                var salient = chronicle.GetSalientIndexForAi(profile.AiId);
                for (int i = 0; i < salient.Count; i++)
                {
                    var rec = salient[i];
                    if (string.IsNullOrWhiteSpace(rec.Text) || seen.Contains(rec.Text)) continue;
                    float score = ScoreCandidate(
                        rec.Section, rec.TargetAiId, rec.TargetName, rec.Subject, rec.EmotionalWeight,
                        currentSection, targetAiId, targetName, subjectName);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestAncientOrCore = rec.Text;
                    }
                }
            }

            if (!string.IsNullOrEmpty(bestAncientOrCore) && picked.Count < maxResults && seen.Add(bestAncientOrCore))
            {
                picked.Add(bestAncientOrCore);
            }

            // 3. Include latest EraSummary so AI retains long-arc self-narrative across tens/hundreds of sections
            if (picked.Count < maxResults && profile.EraSummaries != null && profile.EraSummaries.Count > 0)
            {
                string era = profile.EraSummaries[profile.EraSummaries.Count - 1];
                if (!string.IsNullOrWhiteSpace(era) && seen.Add(era))
                {
                    picked.Add(era);
                }
            }

            return picked.Count > 0 ? picked.ToArray() : Array.Empty<string>();
        }

        private static float ScoreCandidate(
            int entrySection, int entryOtherId, string entryOtherName, string entrySubject, float emotionalWeight,
            int currentSection, int targetAiId, string targetName, string subjectName)
        {
            float score = Mathf.Abs(emotionalWeight) * 2.0f;

            // Strong match on the exact rival currently facing this AI
            if (targetAiId >= 0 && entryOtherId == targetAiId)
            {
                score += 4.0f;
            }
            else if (!string.IsNullOrEmpty(targetName) && !string.IsNullOrEmpty(entryOtherName)
                     && string.Equals(entryOtherName, targetName, StringComparison.OrdinalIgnoreCase))
            {
                score += 3.5f;
            }

            // Strong match on the exact weapon or hero class currently in play
            if (!string.IsNullOrEmpty(subjectName) && !string.IsNullOrEmpty(entrySubject)
                && entrySubject.IndexOf(subjectName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                score += 3.0f;
            }

            // Nostalgia / deep-history bonus: memories from >= 5 sections ago resurface vividly!
            int age = currentSection - entrySection;
            if (age >= 5)
            {
                score += 1.5f;
            }

            return score;
        }
    }
}
