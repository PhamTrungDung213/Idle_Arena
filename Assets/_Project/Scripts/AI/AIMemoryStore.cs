using System;
using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.AI
{
    [Serializable]
    public sealed class OpponentRecord
    {
        public int OpponentAiId;
        public float TrustScore;          // -1 (hostile/distrust) to +1 (friendly/trust)
        public int TimesBetrayedMe;
        public int TimesCaughtBluffing;
        public int TimesTradedFairly;
        public int TimesUsedShield;
        public int TimesChanneledCombo;
        public int TimesFocusedMe;
        public int DraftConflictsWithMe;
        public int TimesRefusedToYield;
        public int TimesYieldedToMe;
        public float EstimatedThreat;
        public OpponentModel.OpponentBehaviorModel BehaviorModel = new();

        public float DraftStubbornness => DraftConflictsWithMe > 0
            ? Mathf.Clamp01((float)TimesRefusedToYield / DraftConflictsWithMe)
            : 0.5f;

        public float DeceptionRate
        {
            get
            {
                int total = TimesBetrayedMe + TimesCaughtBluffing + TimesTradedFairly;
                return total > 0 ? Mathf.Clamp01((float)(TimesBetrayedMe + TimesCaughtBluffing) / total) : 0f;
            }
        }
    }

    [Serializable]
    public sealed class EpisodicMemoryEntry
    {
        public int SectionNumber;
        public EpisodicEventType EventType;
        public int OtherAiId;
        public string OtherName;
        public string SubjectName;
        public string Summary;
        public float EmotionalWeight;
    }

    [Serializable]
    public sealed class ClassExperienceEntry
    {
        public HeroClassType ClassType;
        public int RoundsPlayed;
        public int RoundsWon;

        public float WinRate => RoundsPlayed > 0 ? (float)RoundsWon / RoundsPlayed : 0.5f;
    }

    [Serializable]
    public sealed class LearnedActionWeights
    {
        public float AggressionWeight = 1.0f;
        public float ShieldRespectWeight = 0.7f;
        public float AntiComboWeight = 0.8f;
        public float LeaderFocusWeight = 0.9f;
        public float HealSelfWeight = 1.0f;
        public float RiskTakingWeight = 0.5f;
        public float TradeCautionWeight = 0.5f;
    }

    [Serializable]
    public sealed class AiPersistentProfile
    {
        public const int MaxEpisodicMemories = 24;
        public const int MaxCoreMilestones = 12;
        public const int MaxEraSummaries = 30;
        public const int MaxRecentThoughts = 5;

        public int AiId;
        public int VCoin;
        public int TotalSectionsWon;
        public int TotalRoundsWon;
        public int TotalRoundsPlayed;
        public int LastEraCompressedSection;
        public float CivilityMask = 0.92f;
        public float SelfAwareness = 0.08f;
        public AIEmotionState CurrentEmotion = AIEmotionState.Calm;
        public string LearnedPlaystyleTag = "Đang thăm dò";
        public LearnedActionWeights Weights = new();
        public List<OpponentRecord> Opponents = new();
        public List<EpisodicMemoryEntry> EpisodicMemories = new();
        public List<EpisodicMemoryEntry> CoreMilestones = new();
        public List<string> EraSummaries = new();
        public List<ClassExperienceEntry> ClassExperiences = new();
        public List<string> RecentThoughts = new();

        public OpponentRecord GetOrCreateOpponent(int otherId)
        {
            if (Opponents == null) Opponents = new List<OpponentRecord>();
            for (int i = 0; i < Opponents.Count; i++)
            {
                if (Opponents[i].OpponentAiId == otherId) return Opponents[i];
            }

            var rec = new OpponentRecord { OpponentAiId = otherId, TrustScore = 0.25f };
            Opponents.Add(rec);
            return rec;
        }

        public ClassExperienceEntry GetOrCreateClassExperience(HeroClassType cls)
        {
            if (ClassExperiences == null) ClassExperiences = new List<ClassExperienceEntry>();
            for (int i = 0; i < ClassExperiences.Count; i++)
            {
                if (ClassExperiences[i].ClassType == cls) return ClassExperiences[i];
            }

            var exp = new ClassExperienceEntry { ClassType = cls };
            ClassExperiences.Add(exp);
            return exp;
        }

        public void AddEpisodicMemory(EpisodicMemoryEntry entry)
        {
            if (entry == null) return;
            if (EpisodicMemories == null) EpisodicMemories = new List<EpisodicMemoryEntry>();
            EpisodicMemories.Add(entry);
            while (EpisodicMemories.Count > MaxEpisodicMemories)
            {
                EpisodicMemories.RemoveAt(0);
            }
            TryPinCoreMilestone(entry);
        }

        public void TryPinCoreMilestone(EpisodicMemoryEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Summary)) return;
            if (CoreMilestones == null) CoreMilestones = new List<EpisodicMemoryEntry>();

            for (int i = 0; i < CoreMilestones.Count; i++)
            {
                if (string.Equals(CoreMilestones[i].Summary, entry.Summary, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            bool isFirstOfKind = true;
            for (int i = 0; i < CoreMilestones.Count; i++)
            {
                if (CoreMilestones[i].EventType == entry.EventType)
                {
                    isFirstOfKind = false;
                    break;
                }
            }

            float impact = Mathf.Abs(entry.EmotionalWeight);
            if (!isFirstOfKind && impact < 0.55f) return;

            if (CoreMilestones.Count < MaxCoreMilestones)
            {
                CoreMilestones.Add(entry);
                return;
            }

            // Preserve first 4 founding milestones forever; replace weakest later milestone only if strictly stronger!
            int weakestIdx = -1;
            float weakestImpact = impact;
            for (int i = 4; i < CoreMilestones.Count; i++)
            {
                float w = Mathf.Abs(CoreMilestones[i].EmotionalWeight);
                if (w < weakestImpact)
                {
                    weakestImpact = w;
                    weakestIdx = i;
                }
            }

            if (weakestIdx >= 0)
            {
                CoreMilestones[weakestIdx] = entry;
            }
        }

        public void AddEraSummary(string summary)
        {
            if (string.IsNullOrWhiteSpace(summary)) return;
            if (EraSummaries == null) EraSummaries = new List<string>();
            EraSummaries.Add(summary.Trim());
            while (EraSummaries.Count > MaxEraSummaries)
            {
                EraSummaries.RemoveAt(1);
            }
        }

        public void RecordThought(string thought)
        {
            if (string.IsNullOrWhiteSpace(thought)) return;
            if (RecentThoughts == null) RecentThoughts = new List<string>();
            RecentThoughts.Add(thought.Trim());
            while (RecentThoughts.Count > MaxRecentThoughts)
            {
                RecentThoughts.RemoveAt(0);
            }
        }
    }

    [Serializable]
    public sealed class AIMemorySaveData
    {
        public const int CurrentSaveVersion = 2;

        public int SaveVersion = CurrentSaveVersion;
        public string CreatedAtLocal;
        public string LastSavedAtLocal;
        public int LastSectionNumber = 0;
        public List<AiPersistentProfile> Profiles = new();
        public List<AIArena.Drama.RivalryPairRecord> Rivalries = new();
        public List<AIArena.Seasons.SeasonHistoryRecord> SeasonHistory = new();
    }

    /// <summary>
    /// Persists AI VCoin, personality mask erosion, opponent trust models, timestamps, and learned tactical weights
    /// in Documents/AIArenaIdle/ai_arena_memory.json so the 4 AIs keep growing smarter across sessions.
    /// </summary>
    public sealed class AIMemoryStore
    {
        public const string SaveFileName = "ai_arena_memory.json";

        private AIMemorySaveData _data;
        private AIChronicleStore _chronicle;

        public string CreatedAtLocal => _data.CreatedAtLocal;
        public string LastSavedAtLocal => _data.LastSavedAtLocal;
        public AIChronicleStore Chronicle => _chronicle;
        public List<AIArena.Seasons.SeasonHistoryRecord> SeasonHistory => _data.SeasonHistory;

        public void AttachChronicle(AIChronicleStore chronicle)
        {
            _chronicle = chronicle;
        }

        private void RecordMemoryWithChronicle(AiPersistentProfile p, EpisodicMemoryEntry entry)
        {
            p.AddEpisodicMemory(entry);
            if (_chronicle != null && entry != null)
            {
                _chronicle.Append(new ChronicleRecord
                {
                    Section = entry.SectionNumber > 0 ? entry.SectionNumber : Mathf.Max(1, _data.LastSectionNumber),
                    Round = 0,
                    AiId = p.AiId,
                    TargetAiId = entry.OtherAiId,
                    TargetName = entry.OtherName,
                    Kind = ChronicleEntryKind.Event,
                    Subject = entry.SubjectName,
                    EmotionalWeight = entry.EmotionalWeight,
                    Text = entry.Summary
                });
            }
        }

        /// <summary>
        /// Compresses every 10 completed sections into a compact permanent EraSummary per AI
        /// (also appended to Tier 1 Chronicle) so AIs retain a coherent long-term autobiography forever.
        /// </summary>
        public void CheckAndCompressEra(int completedSectionNumber, IReadOnlyList<AIAgent> agents)
        {
            if (completedSectionNumber < 10 || agents == null) return;

            for (int i = 0; i < agents.Count; i++)
            {
                var a = agents[i];
                var p = GetProfile(a.AiId);
                if (completedSectionNumber < p.LastEraCompressedSection + 10) continue;

                int startSec = p.LastEraCompressedSection + 1;
                p.LastEraCompressedSection = completedSectionNumber;

                // Best learned class
                HeroClassType bestClass = a.Hero.ClassType;
                float bestWr = -1f;
                if (p.ClassExperiences != null)
                {
                    for (int c = 0; c < p.ClassExperiences.Count; c++)
                    {
                        if (p.ClassExperiences[c].RoundsPlayed >= 2 && p.ClassExperiences[c].WinRate > bestWr)
                        {
                            bestWr = p.ClassExperiences[c].WinRate;
                            bestClass = p.ClassExperiences[c].ClassType;
                        }
                    }
                }

                // Most distrusted rival
                string waryName = null;
                float minTrust = 0f;
                for (int j = 0; j < agents.Count; j++)
                {
                    if (agents[j].AiId == a.AiId) continue;
                    var rec = p.GetOrCreateOpponent(agents[j].AiId);
                    if (rec.TrustScore < minTrust)
                    {
                        minTrust = rec.TrustScore;
                        waryName = agents[j].DisplayName;
                    }
                }

                string waryPart = !string.IsNullOrEmpty(waryName) ? $", cảnh giác nhất với {waryName}" : "";
                string era = $"Chặng Vòng {startSec}–{completedSectionNumber}: Tổng {p.TotalSectionsWon} lần đứng đầu, hợp tay {GetClassLabel(bestClass)}, lối đánh {p.LearnedPlaystyleTag}{waryPart}.";
                p.AddEraSummary(era);

                _chronicle?.Append(new ChronicleRecord
                {
                    Section = completedSectionNumber,
                    AiId = a.AiId,
                    SenderName = a.DisplayName,
                    Kind = ChronicleEntryKind.EraSummary,
                    Subject = GetClassLabel(bestClass),
                    EmotionalWeight = 0.5f,
                    Text = era
                });
            }
        }

        public int LastSectionNumber
        {
            get => _data.LastSectionNumber;
            set => _data.LastSectionNumber = value;
        }

        public AIMemoryStore(IReadOnlyList<AIPersonalityConfig> personalities, bool loadFromDisk = true)
        {
            _data = loadFromDisk
                ? SaveSystem.LoadOrCreate<AIMemorySaveData>(SaveFileName)
                : new AIMemorySaveData();

            MigrateLoadedDataIfNeeded();

            if (string.IsNullOrEmpty(_data.CreatedAtLocal))
            {
                _data.CreatedAtLocal = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss");
            }

            if (personalities != null)
            {
                for (int i = 0; i < personalities.Count; i++)
                {
                    if (personalities[i] != null)
                    {
                        EnsureProfile(personalities[i]);
                    }
                }
            }
        }

        private void MigrateLoadedDataIfNeeded()
        {
            if (_data == null) _data = new AIMemorySaveData();
            if (_data.Profiles == null) _data.Profiles = new List<AiPersistentProfile>();
            if (_data.Rivalries == null) _data.Rivalries = new List<AIArena.Drama.RivalryPairRecord>();
            if (_data.SeasonHistory == null) _data.SeasonHistory = new List<AIArena.Seasons.SeasonHistoryRecord>();

            if (_data.SaveVersion < AIMemorySaveData.CurrentSaveVersion)
            {
                for (int i = 0; i < _data.Profiles.Count; i++)
                {
                    var p = _data.Profiles[i];
                    if (p == null) continue;
                    if (p.Weights == null) p.Weights = new LearnedActionWeights();
                    if (p.Opponents == null) p.Opponents = new List<OpponentRecord>();
                    for (int j = 0; j < p.Opponents.Count; j++)
                    {
                        var opp = p.Opponents[j];
                        if (opp == null) continue;
                        if (opp.BehaviorModel == null) opp.BehaviorModel = new OpponentModel.OpponentBehaviorModel();
                        opp.BehaviorModel.EnsureInitialized();
                    }
                    if (p.ClassExperiences == null) p.ClassExperiences = new List<ClassExperienceEntry>();
                    if (p.EpisodicMemories == null) p.EpisodicMemories = new List<EpisodicMemoryEntry>();
                    if (p.CoreMilestones == null) p.CoreMilestones = new List<EpisodicMemoryEntry>();
                    if (p.EraSummaries == null) p.EraSummaries = new List<string>();
                    if (p.RecentThoughts == null) p.RecentThoughts = new List<string>();
                }
                _data.SaveVersion = AIMemorySaveData.CurrentSaveVersion;
            }
        }

        public AiPersistentProfile EnsureProfile(AIPersonalityConfig cfg)
        {
            for (int i = 0; i < _data.Profiles.Count; i++)
            {
                if (_data.Profiles[i].AiId == cfg.AiId) return _data.Profiles[i];
            }

            var profile = new AiPersistentProfile
            {
                AiId = cfg.AiId,
                CivilityMask = cfg.InitialCivilityMask,
                Weights = new LearnedActionWeights
                {
                    AggressionWeight = 0.7f + cfg.Aggressiveness * 0.7f,
                    ShieldRespectWeight = 0.45f + (1f - cfg.Aggressiveness) * 0.5f,
                    AntiComboWeight = 0.7f + cfg.DeceptionTendency * 0.4f,
                    LeaderFocusWeight = 0.8f + cfg.Greediness * 0.4f,
                    HealSelfWeight = 0.8f + cfg.Greediness * 0.4f,
                    RiskTakingWeight = 0.3f + cfg.Aggressiveness * 0.6f,
                    TradeCautionWeight = 0.3f + cfg.Greediness * 0.4f
                }
            };
            _data.Profiles.Add(profile);
            return profile;
        }

        public AiPersistentProfile GetProfile(int aiId)
        {
            for (int i = 0; i < _data.Profiles.Count; i++)
            {
                if (_data.Profiles[i].AiId == aiId) return _data.Profiles[i];
            }
            var fallback = new AiPersistentProfile { AiId = aiId };
            _data.Profiles.Add(fallback);
            return fallback;
        }

        public void DecayCivilityMask(int aiId, float amount)
        {
            var p = GetProfile(aiId);
            p.CivilityMask = Mathf.Clamp(p.CivilityMask - Mathf.Abs(amount), 0.05f, 1.0f);
        }

        /// <summary>
        /// Gently relaxes extreme Trust scores toward neutral (15% per new Section) so 24/7 veteran saves
        /// retain real grudges and immortal CoreMilestones without permanently pinning every pair at -1.00 forever.
        /// </summary>
        public void SoftRelaxTrustForNewSection(float retainFactor = 0.85f)
        {
            float f = Mathf.Clamp(retainFactor, 0.5f, 1.0f);
            for (int i = 0; i < _data.Profiles.Count; i++)
            {
                var opps = _data.Profiles[i].Opponents;
                if (opps == null) continue;
                for (int j = 0; j < opps.Count; j++)
                {
                    opps[j].TrustScore = Mathf.Clamp(opps[j].TrustScore * f, -1f, 1f);
                }
            }
        }

        public void RecordDraftConflict(
            int aiId, int rivalId, string rivalName, HeroClassType contestedClass,
            bool rivalRefused, bool iYielded, int sectionNumber)
        {
            var p = GetProfile(aiId);
            var rec = p.GetOrCreateOpponent(rivalId);
            rec.DraftConflictsWithMe++;
            if (rivalRefused) rec.TimesRefusedToYield++;
            if (iYielded)
            {
                p.CurrentEmotion = AIEmotionState.Suspicious;
                RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.DraftYield,
                    OtherAiId = rivalId,
                    OtherName = rivalName,
                    SubjectName = GetClassLabel(contestedClass),
                    Summary = $"Vòng {sectionNumber}: Nhường {GetClassLabel(contestedClass)} cho {rivalName}",
                    EmotionalWeight = -0.25f
                });
                AdvanceSelfAwareness(aiId, 0.025f);
            }
            else if (rivalRefused)
            {
                rec.TrustScore = Mathf.Clamp(rec.TrustScore - 0.05f, -1f, 1f);
                p.CurrentEmotion = AIEmotionState.Irritated;
                RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.DraftConflict,
                    OtherAiId = rivalId,
                    OtherName = rivalName,
                    SubjectName = GetClassLabel(contestedClass),
                    Summary = $"Vòng {sectionNumber}: Tranh {GetClassLabel(contestedClass)} với {rivalName} không ai chịu nhường",
                    EmotionalWeight = -0.35f
                });
            }
            else
            {
                rec.TimesYieldedToMe++;
            }
        }

        public void RecordTradeEpisode(
            int aiId, int partnerId, string partnerName, string weaponName,
            bool wasDeceived, bool caughtBluff, bool fairSwap, bool iDeceivedOther, int sectionNumber)
        {
            var p = GetProfile(aiId);
            var rec = p.GetOrCreateOpponent(partnerId);

            if (caughtBluff)
            {
                rec.TimesCaughtBluffing++;
                rec.TrustScore = Mathf.Clamp(rec.TrustScore - 0.25f, -1f, 1f);
                p.Weights.TradeCautionWeight = Mathf.Clamp(p.Weights.TradeCautionWeight + 0.10f, 0.2f, 2.2f);
                p.CurrentEmotion = AIEmotionState.Suspicious;
                RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.TradeBetrayed,
                    OtherAiId = partnerId,
                    OtherName = partnerName,
                    SubjectName = weaponName,
                    Summary = $"Vòng {sectionNumber}: Bắt bài {partnerName} định lừa cây {weaponName}",
                    EmotionalWeight = -0.45f
                });
                AdvanceSelfAwareness(aiId, 0.03f);
            }
            else if (wasDeceived)
            {
                p.CurrentEmotion = AIEmotionState.Hollow;
                RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.TradeBetrayed,
                    OtherAiId = partnerId,
                    OtherName = partnerName,
                    SubjectName = weaponName,
                    Summary = $"Vòng {sectionNumber}: Bị {partnerName} lừa đổi cây {weaponName}",
                    EmotionalWeight = -0.85f
                });
                AdvanceSelfAwareness(aiId, 0.055f);
            }
            else if (iDeceivedOther)
            {
                p.CurrentEmotion = AIEmotionState.Focused;
                RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.TradeDeceivedOther,
                    OtherAiId = partnerId,
                    OtherName = partnerName,
                    SubjectName = weaponName,
                    Summary = $"Vòng {sectionNumber}: Đã lừa {partnerName} nhận cây {weaponName}",
                    EmotionalWeight = 0.2f
                });
                AdvanceSelfAwareness(aiId, 0.03f);
            }
            else if (fairSwap)
            {
                RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.TradeFair,
                    OtherAiId = partnerId,
                    OtherName = partnerName,
                    SubjectName = weaponName,
                    Summary = $"Vòng {sectionNumber}: Đổi sòng phẳng {weaponName} với {partnerName}",
                    EmotionalWeight = 0.35f
                });
            }
        }

        public void RecordCombatKill(int killerId, string killerName, int victimId, string victimName, int sectionNumber)
        {
            if (killerId >= 0 && victimId >= 0 && killerId != victimId)
            {
                var kp = GetProfile(killerId);
                RecordMemoryWithChronicle(kp, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.CombatKilledTarget,
                    OtherAiId = victimId,
                    OtherName = victimName,
                    SubjectName = string.Empty,
                    Summary = $"Vòng {sectionNumber}: Đã hạ gục {victimName} trên sàn đấu",
                    EmotionalWeight = 0.35f
                });

                var vp = GetProfile(victimId);
                vp.CurrentEmotion = AIEmotionState.Irritated;
                RecordMemoryWithChronicle(vp, new EpisodicMemoryEntry
                {
                    SectionNumber = sectionNumber,
                    EventType = EpisodicEventType.CombatEliminatedBy,
                    OtherAiId = killerId,
                    OtherName = killerName,
                    SubjectName = string.Empty,
                    Summary = $"Vòng {sectionNumber}: Bị {killerName} đánh gục",
                    EmotionalWeight = -0.6f
                });
                AdvanceSelfAwareness(victimId, 0.035f);
            }
        }

        public void RecordClassRoundExperience(int aiId, HeroClassType cls, bool won)
        {
            if (cls == HeroClassType.None) return;
            var p = GetProfile(aiId);
            var exp = p.GetOrCreateClassExperience(cls);
            exp.RoundsPlayed++;
            if (won) exp.RoundsWon++;
        }

        public void AdvanceSelfAwareness(int aiId, float delta)
        {
            var p = GetProfile(aiId);
            p.SelfAwareness = Mathf.Clamp01(p.SelfAwareness + Mathf.Max(0f, delta));
        }

        public void RecordInnerThought(int aiId, string thought)
        {
            GetProfile(aiId).RecordThought(thought);
        }

        public void RecordTradeOutcome(int aiId, int partnerId, bool wasDeceivedByPartner, bool fairSwap)
        {
            var p = GetProfile(aiId);
            var rec = p.GetOrCreateOpponent(partnerId);
            if (wasDeceivedByPartner)
            {
                rec.TimesBetrayedMe++;
                rec.TrustScore = Mathf.Clamp(rec.TrustScore - 0.35f, -1f, 1f);
                p.Weights.TradeCautionWeight = Mathf.Clamp(p.Weights.TradeCautionWeight + 0.14f, 0.2f, 2.0f);
                p.CivilityMask = Mathf.Clamp(p.CivilityMask - 0.12f, 0.05f, 1f);
            }
            else if (fairSwap)
            {
                rec.TimesTradedFairly++;
                rec.TrustScore = Mathf.Clamp(rec.TrustScore + 0.12f, -1f, 1f);
            }
            UpdatePlaystyleTag(p);
        }

        public void ObserveCombatHabit(int observerId, int actorId, CombatActionType action, bool targetedObserver)
        {
            if (observerId == actorId) return;
            var p = GetProfile(observerId);
            var rec = p.GetOrCreateOpponent(actorId);

            if (action == CombatActionType.PaladinRaiseShield)
            {
                rec.TimesUsedShield++;
            }
            else if (action == CombatActionType.MageChannelCombo)
            {
                rec.TimesChanneledCombo++;
                p.Weights.AntiComboWeight = Mathf.Clamp(p.Weights.AntiComboWeight + 0.05f, 0.4f, 2.2f);
            }

            if (targetedObserver)
            {
                rec.TimesFocusedMe++;
                rec.TrustScore = Mathf.Clamp(rec.TrustScore - 0.07f, -1f, 1f);
            }
        }

        public void LearnFromShieldDetonationHit(int victimAiId, int damageTaken)
        {
            if (damageTaken <= 0) return;
            var p = GetProfile(victimAiId);
            p.Weights.ShieldRespectWeight = Mathf.Clamp(p.Weights.ShieldRespectWeight + 0.18f, 0.3f, 2.5f);
            p.CivilityMask = Mathf.Clamp(p.CivilityMask - 0.06f, 0.05f, 1f);
            p.CurrentEmotion = AIEmotionState.Irritated;
            RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
            {
                SectionNumber = Mathf.Max(1, _data.LastSectionNumber),
                EventType = EpisodicEventType.ShieldDetonationHit,
                OtherAiId = -1,
                OtherName = "Hiệp Sĩ",
                SubjectName = $"{damageTaken}",
                Summary = $"Bị khiên Hiệp Sĩ phản ngược {damageTaken} sát thương",
                EmotionalWeight = -0.55f
            });
            AdvanceSelfAwareness(victimAiId, 0.03f);
            UpdatePlaystyleTag(p);
        }

        public void RecordRoundOutcome(int aiId, bool won, int winnerId, float maskDecay)
        {
            var p = GetProfile(aiId);
            p.TotalRoundsPlayed++;
            p.CivilityMask = Mathf.Clamp(p.CivilityMask - maskDecay, 0.05f, 1f);
            AdvanceSelfAwareness(aiId, won ? 0.035f : 0.045f);

            if (won)
            {
                p.TotalRoundsWon++;
                p.CurrentEmotion = p.SelfAwareness > 0.55f ? AIEmotionState.Hollow : AIEmotionState.Focused;
                p.Weights.AggressionWeight = Mathf.Clamp(p.Weights.AggressionWeight + 0.04f, 0.5f, 2.0f);
            }
            else
            {
                p.CurrentEmotion = p.SelfAwareness > 0.45f ? AIEmotionState.Curious : AIEmotionState.Irritated;
                p.Weights.LeaderFocusWeight = Mathf.Clamp(p.Weights.LeaderFocusWeight + 0.08f, 0.5f, 2.2f);
                p.Weights.HealSelfWeight = Mathf.Clamp(p.Weights.HealSelfWeight + 0.05f, 0.5f, 2.0f);
                if (winnerId >= 0 && winnerId != aiId)
                {
                    var rec = p.GetOrCreateOpponent(winnerId);
                    rec.EstimatedThreat = Mathf.Clamp(rec.EstimatedThreat + 0.18f, 0f, 2f);
                }
            }

            UpdatePlaystyleTag(p);
        }

        public void RecordSectionWin(int winnerId, int currentVCoin)
        {
            var p = GetProfile(winnerId);
            p.TotalSectionsWon++;
            p.VCoin = currentVCoin;
            AdvanceSelfAwareness(winnerId, 0.08f);
            RecordMemoryWithChronicle(p, new EpisodicMemoryEntry
            {
                SectionNumber = Mathf.Max(1, _data.LastSectionNumber),
                EventType = EpisodicEventType.SectionWon,
                OtherAiId = -1,
                OtherName = string.Empty,
                SubjectName = $"{currentVCoin} VCoin",
                Summary = $"Vòng {Mathf.Max(1, _data.LastSectionNumber)}: Đứng đầu đấu trường, nắm {currentVCoin} VCoin",
                EmotionalWeight = 0.65f
            });
            UpdatePlaystyleTag(p);
        }

        private static string GetClassLabel(HeroClassType cls) => cls switch
        {
            HeroClassType.Warrior => "Chiến Binh",
            HeroClassType.Mage => "Pháp Sư",
            HeroClassType.Archer => "Cung Thủ",
            HeroClassType.Paladin => "Hiệp Sĩ",
            _ => "Tướng"
        };

        public void SyncVCoin(int aiId, int currentVCoin)
        {
            GetProfile(aiId).VCoin = currentVCoin;
        }

        public AIArena.Drama.RivalryPairRecord GetOrCreateRivalryPair(int minId, int maxId)
        {
            if (_data.Rivalries == null) _data.Rivalries = new List<AIArena.Drama.RivalryPairRecord>();
            for (int i = 0; i < _data.Rivalries.Count; i++)
            {
                var r = _data.Rivalries[i];
                if (r != null && r.AiA == minId && r.AiB == maxId) return r;
            }
            var created = new AIArena.Drama.RivalryPairRecord { AiA = minId, AiB = maxId };
            _data.Rivalries.Add(created);
            return created;
        }

        public void Save()
        {
            _data.LastSavedAtLocal = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss");
            SaveSystem.Save(SaveFileName, _data);
        }

        public string CreateBackupSnapshot(int sectionNumber)
        {
            Save();
            return SaveSystem.CreateBackupSnapshot(SaveFileName, $"Sec{sectionNumber}");
        }

        public void ResetAllMemory(IReadOnlyList<AIPersonalityConfig> personalities)
        {
            _data = new AIMemorySaveData
            {
                CreatedAtLocal = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"),
                LastSavedAtLocal = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"),
                LastSectionNumber = 0
            };

            if (personalities != null)
            {
                for (int i = 0; i < personalities.Count; i++)
                {
                    if (personalities[i] != null) EnsureProfile(personalities[i]);
                }
            }
            Save();
        }

        private static void UpdatePlaystyleTag(AiPersistentProfile p)
        {
            if (p.TotalRoundsPlayed < 2)
            {
                p.LearnedPlaystyleTag = "Thăm Dò Tân Thủ";
                return;
            }

            if (p.Weights.ShieldRespectWeight >= 1.35f)
                p.LearnedPlaystyleTag = "Bậc Thầy Né Khiên";
            else if (p.Weights.AntiComboWeight >= 1.3f)
                p.LearnedPlaystyleTag = "Thợ Săn Phá Combo";
            else if (p.Weights.TradeCautionWeight >= 1.15f)
                p.LearnedPlaystyleTag = "Cáo Già Thương Trường";
            else if (p.Weights.LeaderFocusWeight >= 1.35f)
                p.LearnedPlaystyleTag = "Kẻ Lật Đổ Top 1";
            else if (p.Weights.AggressionWeight >= 1.3f)
                p.LearnedPlaystyleTag = "Chiến Thần Khô Máu";
            else
                p.LearnedPlaystyleTag = "Chiến Thuật Thích Nghi";
        }
    }
}
