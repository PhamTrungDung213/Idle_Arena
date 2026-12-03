using AIArena.AI;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Diplomacy
{
    /// <summary>
    /// Persistent pairwise Trust matrix Trust[fromAi -> toAi] in [-1, 1], backed directly by AIMemoryStore
    /// so relationship consequences persist seamlessly across rounds, sections, and restarts without duplicate files.
    /// </summary>
    public sealed class TrustMatrix
    {
        private readonly AIMemoryStore _memoryStore;

        public TrustMatrix(AIMemoryStore memoryStore)
        {
            _memoryStore = memoryStore;
        }

        public float GetTrust(int fromAiId, int toAiId)
        {
            if (_memoryStore == null || fromAiId == toAiId || fromAiId < 0 || toAiId < 0) return 0f;
            return _memoryStore.GetProfile(fromAiId).GetOrCreateOpponent(toAiId).TrustScore;
        }

        public float AdjustTrust(int fromAiId, int toAiId, float delta)
        {
            if (_memoryStore == null || fromAiId == toAiId || fromAiId < 0 || toAiId < 0) return 0f;
            var rec = _memoryStore.GetProfile(fromAiId).GetOrCreateOpponent(toAiId);
            rec.TrustScore = Mathf.Clamp(rec.TrustScore + delta, -1f, 1f);
            return rec.TrustScore;
        }

        public void RecordBetrayalConsequences(
            int betrayerAiId,
            string betrayerName,
            int victimAiId,
            string victimName,
            PactType brokenType,
            float civilityDecay,
            int sectionNumber,
            int roundNumber)
        {
            if (_memoryStore == null || betrayerAiId < 0 || victimAiId < 0 || betrayerAiId == victimAiId) return;

            // Betrayer loses CivilityMask (true ruthless nature exposed)
            _memoryStore.DecayCivilityMask(betrayerAiId, civilityDecay);

            // Victim records high-impact betrayal memory -> automatically pinned into immortal CoreMilestones (12-slot system)!
            var vp = _memoryStore.GetProfile(victimAiId);
            var rec = vp.GetOrCreateOpponent(betrayerAiId);
            rec.TimesBetrayedMe++;
            vp.CurrentEmotion = AIEmotionState.Hollow;

            string pactVi = brokenType == PactType.Alliance ? "Liên minh" : "Đình chiến";
            var entry = new EpisodicMemoryEntry
            {
                SectionNumber = Mathf.Max(1, sectionNumber),
                EventType = EpisodicEventType.DiplomacyBetrayed,
                OtherAiId = betrayerAiId,
                OtherName = betrayerName,
                SubjectName = pactVi,
                Summary = $"Vòng {Mathf.Max(1, sectionNumber)} (Hiệp {Mathf.Max(1, roundNumber)}): Bị {betrayerName} phản bội {pactVi}",
                EmotionalWeight = -0.95f
            };
            vp.AddEpisodicMemory(entry);
            _memoryStore.AdvanceSelfAwareness(victimAiId, 0.06f);

            if (_memoryStore.Chronicle != null)
            {
                _memoryStore.Chronicle.Append(new ChronicleRecord
                {
                    Section = Mathf.Max(1, sectionNumber),
                    Round = Mathf.Max(1, roundNumber),
                    AiId = victimAiId,
                    SenderName = victimName,
                    TargetAiId = betrayerAiId,
                    TargetName = betrayerName,
                    Kind = ChronicleEntryKind.Event,
                    Subject = "DiplomacyBetrayed",
                    EmotionalWeight = -0.95f,
                    Text = entry.Summary
                });
            }
        }
    }
}
