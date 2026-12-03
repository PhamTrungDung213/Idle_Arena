using System.Collections.Generic;
using System.Text;
using AIArena.AI;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Diplomacy
{
    /// <summary>
    /// Core rules engine for Part 2 Consequential Diplomacy:
    /// manages Ceasefire/Alliance lifecycles, FocusFire & one-time Backstab combat multipliers,
    /// betrayal detection (alive >= 3), Trust/Civility/CoreMilestone consequences, Wanted bounties,
    /// and strict event emission via EventBus (zero direct UI or Chat dependencies).
    /// </summary>
    public sealed class DiplomacyService
    {
        private readonly Dictionary<int, int> _currentCycleTargets = new(4);
        private readonly HashSet<int> _proposedThisTurn = new();
        // Per-(proposer, target) rejection cooldown in proposer-turns so AIs don't spam rejected offers every turn,
        // while still permitting a genuine mid-combat retry later once HP/threats shift!
        private readonly Dictionary<int, int> _rejectedPairCooldowns = new();
        private const int RejectedProposalCooldownTurns = 2;

        private AIArena.Seasons.RuleModifierService _ruleModifiers;

        public DiplomacyConfigSO Config { get; }
        public TrustMatrix Trust { get; }
        public DiplomacyState State { get; private set; } = new();

        public bool IsEnabled => Config != null && Config.EnableDiplomacy;
        public float EffectiveBackstabBonusPercent => _ruleModifiers != null && _ruleModifiers.HasActiveModifiers
            ? _ruleModifiers.GetBackstabBonus(Config.BackstabBonusPercent) : Config.BackstabBonusPercent;
        public float EffectiveFocusFireBonusPercent => _ruleModifiers != null && _ruleModifiers.HasActiveModifiers
            ? _ruleModifiers.GetFocusFireBonus(Config.FocusFireBonusPercent) : Config.FocusFireBonusPercent;
        public int EffectiveCeasefireTurns => _ruleModifiers != null && _ruleModifiers.HasActiveModifiers
            ? _ruleModifiers.GetCeasefireTurns(Config.CeasefireTurns) : Config.CeasefireTurns;
        public int EffectiveWantedKillRewardCoin => _ruleModifiers != null && _ruleModifiers.HasActiveModifiers
            ? _ruleModifiers.GetWantedKillReward(Config.WantedKillRewardCoin) : Config.WantedKillRewardCoin;
        public bool IsAllianceEnabledNow => _ruleModifiers == null || _ruleModifiers.IsAllianceEnabled();
        public bool IsTurn1PactBlockedNow => _ruleModifiers != null && _ruleModifiers.IsTurn1PactBlocked();

        public void AttachRuleModifiers(AIArena.Seasons.RuleModifierService rules)
        {
            _ruleModifiers = rules;
        }

        public DiplomacyService(DiplomacyConfigSO config, AIMemoryStore memoryStore)
        {
            Config = config;
            Trust = new TrustMatrix(memoryStore);
        }

        public void RestoreState(DiplomacyState restored)
        {
            State = restored ?? new DiplomacyState();
            if (State.ActivePacts == null) State.ActivePacts = new List<Pact>();
            if (State.WantedList == null) State.WantedList = new List<WantedEntry>();
            if (State.Cooldowns == null) State.Cooldowns = new List<PactCooldownEntry>();
            _currentCycleTargets.Clear();
            _proposedThisTurn.Clear();
            _rejectedPairCooldowns.Clear();
        }

        public void ResetForNewSection()
        {
            State.ClearAll();
            _currentCycleTargets.Clear();
            _proposedThisTurn.Clear();
            _rejectedPairCooldowns.Clear();
        }

        public void ResetForNewRoundStart()
        {
            State.ClearRoundVolatileState();
            _currentCycleTargets.Clear();
            _proposedThisTurn.Clear();
            _rejectedPairCooldowns.Clear();
        }

        public bool HasProposedThisTurn(int aiId) => _proposedThisTurn.Contains(aiId);

        public void MarkProposedThisTurn(int aiId) => _proposedThisTurn.Add(aiId);

        public void ClearProposalTurnFlags() => _proposedThisTurn.Clear();

        public bool WasRejectedThisRound(int proposerAiId, int targetAiId)
        {
            int key = (proposerAiId << 8) | (targetAiId & 0xFF);
            return _rejectedPairCooldowns.TryGetValue(key, out int rem) && rem > 0;
        }

        public void MarkRejectedThisRound(int proposerAiId, int targetAiId)
        {
            int key = (proposerAiId << 8) | (targetAiId & 0xFF);
            _rejectedPairCooldowns[key] = RejectedProposalCooldownTurns;
        }

        public bool DidAiTargetInCycle(int attackerAiId, int targetAiId)
        {
            return _currentCycleTargets.TryGetValue(attackerAiId, out int lastTarget) && lastTarget == targetAiId;
        }

        public bool IsOnCooldown(int aiId) => GetCooldownTurns(aiId) > 0;

        public int GetCooldownTurns(int aiId)
        {
            for (int i = 0; i < State.Cooldowns.Count; i++)
            {
                if (State.Cooldowns[i].AiId == aiId) return Mathf.Max(0, State.Cooldowns[i].RemainingTurns);
            }
            return 0;
        }

        public void SetCooldown(int aiId, int turns)
        {
            if (turns <= 0) return;
            for (int i = 0; i < State.Cooldowns.Count; i++)
            {
                if (State.Cooldowns[i].AiId == aiId)
                {
                    State.Cooldowns[i].RemainingTurns = Mathf.Max(State.Cooldowns[i].RemainingTurns, turns);
                    return;
                }
            }
            State.Cooldowns.Add(new PactCooldownEntry { AiId = aiId, RemainingTurns = turns });
        }

        public bool IsWanted(int aiId, out WantedEntry entry)
        {
            for (int i = 0; i < State.WantedList.Count; i++)
            {
                if (State.WantedList[i].AiId == aiId && State.WantedList[i].RemainingRounds > 0)
                {
                    entry = State.WantedList[i];
                    return true;
                }
            }
            entry = null;
            return false;
        }

        public int GetFirstWantedAiId()
        {
            for (int i = 0; i < State.WantedList.Count; i++)
            {
                if (State.WantedList[i].RemainingRounds > 0) return State.WantedList[i].AiId;
            }
            return -1;
        }

        public Pact GetActivePactBetween(int aiA, int aiB)
        {
            if (aiA == aiB) return null;
            for (int i = 0; i < State.ActivePacts.Count; i++)
            {
                var p = State.ActivePacts[i];
                if (p.Status == PactStatus.Active && p.InvolvesPair(aiA, aiB)) return p;
            }
            return null;
        }

        public bool HasActiveAlliance(int aiId, out int partnerAiId)
        {
            for (int i = 0; i < State.ActivePacts.Count; i++)
            {
                var p = State.ActivePacts[i];
                if (p.Status == PactStatus.Active && p.Type == PactType.Alliance && p.Involves(aiId))
                {
                    partnerAiId = p.GetPartnerId(aiId);
                    return true;
                }
            }
            partnerAiId = -1;
            return false;
        }

        public int CountActivePactsOfType(int aiId, PactType type)
        {
            int count = 0;
            for (int i = 0; i < State.ActivePacts.Count; i++)
            {
                var p = State.ActivePacts[i];
                if (p.Status == PactStatus.Active && p.Type == type && p.Involves(aiId)) count++;
            }
            return count;
        }

        public bool CanCreatePact(int proposerAiId, int targetAiId, PactType type, IReadOnlyList<HeroUnit> allUnits)
        {
            if (!IsEnabled || proposerAiId == targetAiId || proposerAiId < 0 || targetAiId < 0) return false;
            if (type == PactType.Alliance && !IsAllianceEnabledNow) return false;
            if (IsOnCooldown(proposerAiId)) return false;
            if (GetActivePactBetween(proposerAiId, targetAiId) != null) return false;

            int aliveCount = 0;
            bool proposerAlive = false;
            bool targetAlive = false;
            if (allUnits != null)
            {
                for (int i = 0; i < allUnits.Count; i++)
                {
                    var u = allUnits[i];
                    if (u == null || !u.IsAlive || u.IsEliminatedThisRound) continue;
                    aliveCount++;
                    if (u.AiId == proposerAiId) proposerAlive = true;
                    if (u.AiId == targetAiId) targetAlive = true;
                }
            }

            if (aliveCount < 3 || !proposerAlive || !targetAlive) return false;

            int cap = type == PactType.Alliance ? Config.MaxAlliancesPerAi : Config.MaxCeasefiresPerAi;
            if (CountActivePactsOfType(proposerAiId, type) >= cap) return false;
            if (CountActivePactsOfType(targetAiId, type) >= cap) return false;

            return true;
        }

        public Pact CreatePact(
            int aiA, string nameA,
            int aiB, string nameB,
            PactType type,
            int currentTurn,
            bool isSecret = false)
        {
            if (!IsEnabled) return null;

            var pact = new Pact
            {
                PactId = $"pact_{++State.LastPactSeq}",
                Type = type,
                AiA = aiA,
                NameA = nameA ?? $"AI {aiA}",
                AiB = aiB,
                NameB = nameB ?? $"AI {aiB}",
                StartedTurn = currentTurn,
                RemainingTurns = type == PactType.Ceasefire ? Mathf.Max(1, EffectiveCeasefireTurns) : -1,
                IsSecret = isSecret,
                Status = PactStatus.Active,
                BrokenByAiId = -1
            };

            State.ActivePacts.Add(pact);
            PublishPactEvent(pact);
            return pact;
        }

        /// <summary>
        /// Ticks turn start for the acting hero: allows a new proposal this turn, decrements personal cooldown,
        /// decrements Ceasefire durations owned by this actor (honoring clean expiry with +Trust),
        /// and auto-dissolves pacts when <= 2 heroes remain alive.
        /// </summary>
        public void TickActorTurnStart(int actorAiId, IReadOnlyList<HeroUnit> allUnits)
        {
            if (!IsEnabled) return;

            _proposedThisTurn.Remove(actorAiId);
            _currentCycleTargets.Remove(actorAiId);

            // Tick down per-pair rejection cooldowns owned by this actor
            if (_rejectedPairCooldowns.Count > 0)
            {
                var keys = new List<int>(_rejectedPairCooldowns.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    int k = keys[i];
                    if ((k >> 8) != actorAiId) continue;
                    int next = _rejectedPairCooldowns[k] - 1;
                    if (next <= 0) _rejectedPairCooldowns.Remove(k);
                    else _rejectedPairCooldowns[k] = next;
                }
            }

            // Decrement betrayal cooldown for this actor
            for (int i = State.Cooldowns.Count - 1; i >= 0; i--)
            {
                if (State.Cooldowns[i].AiId == actorAiId)
                {
                    State.Cooldowns[i].RemainingTurns--;
                    if (State.Cooldowns[i].RemainingTurns <= 0)
                    {
                        State.Cooldowns.RemoveAt(i);
                    }
                }
            }

            DissolvePactsForDeadOrFinalTwo(allUnits);

            // Decrement Ceasefire turns when its initiator's turn rolls around again
            for (int i = State.ActivePacts.Count - 1; i >= 0; i--)
            {
                var p = State.ActivePacts[i];
                if (p.Type != PactType.Ceasefire || p.Status != PactStatus.Active) continue;
                if (p.AiA != actorAiId) continue;

                p.RemainingTurns--;
                if (p.RemainingTurns <= 0)
                {
                    p.Status = PactStatus.ExpiredHonored;
                    State.ActivePacts.RemoveAt(i);
                    ApplyHonoredBonus(p);
                    PublishPactEvent(p);
                }
            }
        }

        public void DissolvePactsForDeadOrFinalTwo(IReadOnlyList<HeroUnit> allUnits)
        {
            if (State.ActivePacts.Count == 0 || allUnits == null) return;

            int aliveCount = 0;
            for (int i = 0; i < allUnits.Count; i++)
            {
                if (allUnits[i] != null && allUnits[i].IsAlive && !allUnits[i].IsEliminatedThisRound) aliveCount++;
            }

            for (int i = State.ActivePacts.Count - 1; i >= 0; i--)
            {
                var p = State.ActivePacts[i];
                bool aAlive = IsUnitAlive(allUnits, p.AiA);
                bool bAlive = IsUnitAlive(allUnits, p.AiB);

                if (!aAlive || !bAlive || aliveCount <= 2)
                {
                    p.Status = PactStatus.DissolvedNoPenalty;
                    State.ActivePacts.RemoveAt(i);
                    PublishPactEvent(p);
                }
            }
        }

        /// <summary>
        /// Evaluated inside CombatResolver.DealDamage before damage calculation.
        /// Detects Betrayal (active pact + alive >= 3 -> one-time BackstabBonus + full consequences)
        /// or Alliance FocusFireBonus (+8% when matching an ally's current-cycle target).
        /// </summary>
        public void OnAttackBeforeDamage(
            HeroUnit attacker,
            HeroUnit target,
            IReadOnlyList<HeroUnit> allUnits,
            int sectionNumber,
            int roundNumber,
            out float damageMultiplier,
            out bool isBackstab,
            out bool isFocusFire)
        {
            damageMultiplier = 1f;
            isBackstab = false;
            isFocusFire = false;

            if (!IsEnabled || attacker == null || target == null || attacker.AiId == target.AiId) return;

            int aliveCount = CountAlive(allUnits);
            if (aliveCount <= 2)
            {
                // Final 1v1: dissolve remaining pacts cleanly with zero betrayal penalty
                DissolvePactsForDeadOrFinalTwo(allUnits);
                _currentCycleTargets[attacker.AiId] = target.AiId;
                return;
            }

            Pact activePact = GetActivePactBetween(attacker.AiId, target.AiId);
            if (activePact != null)
            {
                // BETRAYAL! Remove pact immediately so BackstabBonus applies ONLY to this 1st hit!
                activePact.Status = PactStatus.BrokenByBetrayal;
                activePact.BrokenByAiId = attacker.AiId;
                State.ActivePacts.Remove(activePact);

                isBackstab = true;
                damageMultiplier *= (1f + Mathf.Max(0f, EffectiveBackstabBonusPercent));

                // Cooldown so betrayer cannot immediately spam new pacts
                SetCooldown(attacker.AiId, Config.PactCooldownTurns);

                // Trust penalties (victim always; witnesses only if pact was public)
                Trust.AdjustTrust(target.AiId, attacker.AiId, Config.TrustBetrayalVictimDelta);
                if (!activePact.IsSecret && allUnits != null)
                {
                    for (int i = 0; i < allUnits.Count; i++)
                    {
                        var other = allUnits[i];
                        if (other == null || other.AiId == attacker.AiId || other.AiId == target.AiId) continue;
                        Trust.AdjustTrust(other.AiId, attacker.AiId, Config.TrustBetrayalWitnessDelta);
                    }
                }

                // CivilityMask decay on betrayer + immortal CoreMilestone on victim
                Trust.RecordBetrayalConsequences(
                    attacker.AiId, attacker.DisplayName,
                    target.AiId, target.DisplayName,
                    activePact.Type,
                    Config.BetrayalCivilityMaskDecay,
                    sectionNumber, roundNumber);

                // Attach / refresh Wanted bounty status on betrayer
                AttachWanted(attacker.AiId, attacker.DisplayName, target.AiId);

                PublishPactEvent(activePact);
                EventBus.Instance.Publish(new DiplomacyBetrayalEvent
                {
                    BetrayerAiId = attacker.AiId,
                    BetrayerName = attacker.DisplayName,
                    VictimAiId = target.AiId,
                    VictimName = target.DisplayName,
                    BrokenPactType = activePact.Type,
                    IsSecret = activePact.IsSecret
                });
            }
            else if (HasActiveAlliance(attacker.AiId, out int allyId) &&
                     allyId != target.AiId &&
                     DidAiTargetInCycle(allyId, target.AiId))
            {
                isFocusFire = true;
                damageMultiplier *= (1f + Mathf.Max(0f, EffectiveFocusFireBonusPercent));
            }

            _currentCycleTargets[attacker.AiId] = target.AiId;
        }

        /// <summary>
        /// Called inside CombatResolver when an attack kills a target:
        /// dissolves victim's pacts cleanly (no penalty) and pays Wanted bounty strictly once if victim was Wanted.
        /// </summary>
        public int OnUnitKilled(HeroUnit killer, HeroUnit victim, IReadOnlyList<HeroUnit> allUnits)
        {
            if (victim == null) return 0;

            DissolvePactsForDeadOrFinalTwo(allUnits);

            if (!IsEnabled || killer == null || killer.AiId == victim.AiId) return 0;
            if (!IsWanted(victim.AiId, out WantedEntry w)) return 0;

            // Remove BEFORE paying so bounty can never be double-paid
            State.WantedList.Remove(w);
            int bounty = Mathf.Max(0, w.BountyCoin);
            if (bounty > 0)
            {
                killer.Wallet.AddCoin(bounty);
            }

            EventBus.Instance.Publish(new WantedStatusChangedEvent
            {
                AiId = victim.AiId,
                DisplayName = victim.DisplayName,
                IsWanted = false,
                RemainingRounds = 0,
                BountyCoin = bounty,
                ClaimedByAiId = killer.AiId,
                ClaimedByName = killer.DisplayName
            });

            return bounty;
        }

        /// <summary>
        /// Called at the end of a round: honors surviving pacts (+Trust), clears round-scoped pacts/cooldowns,
        /// and ticks down Wanted durations across rounds.
        /// </summary>
        public void OnRoundEnded()
        {
            if (!IsEnabled) return;

            for (int i = State.ActivePacts.Count - 1; i >= 0; i--)
            {
                var p = State.ActivePacts[i];
                p.Status = PactStatus.ExpiredHonored;
                ApplyHonoredBonus(p);
                PublishPactEvent(p);
            }
            State.ClearRoundVolatileState();
            _currentCycleTargets.Clear();
            _proposedThisTurn.Clear();
            _rejectedPairCooldowns.Clear();

            for (int i = State.WantedList.Count - 1; i >= 0; i--)
            {
                var w = State.WantedList[i];
                w.RemainingRounds--;
                if (w.RemainingRounds <= 0)
                {
                    State.WantedList.RemoveAt(i);
                    EventBus.Instance.Publish(new WantedStatusChangedEvent
                    {
                        AiId = w.AiId,
                        DisplayName = w.DisplayName,
                        IsWanted = false,
                        RemainingRounds = 0,
                        BountyCoin = 0,
                        ClaimedByAiId = -1,
                        ClaimedByName = string.Empty
                    });
                }
            }
        }

        public string BuildSummaryForAgent(int aiId)
        {
            if (!IsEnabled) return string.Empty;
            var sb = new StringBuilder(128);
            for (int i = 0; i < State.ActivePacts.Count; i++)
            {
                var p = State.ActivePacts[i];
                if (p.Status != PactStatus.Active || !p.Involves(aiId)) continue;
                string label = p.Type == PactType.Alliance ? "Liên minh" : $"Đình chiến ({p.RemainingTurns} lượt)";
                sb.Append($"{label} với {p.GetPartnerName(aiId)}; ");
            }
            for (int i = 0; i < State.WantedList.Count; i++)
            {
                var w = State.WantedList[i];
                if (w.RemainingRounds > 0)
                {
                    sb.Append($"{w.DisplayName} đang TRUY NÃ ({w.RemainingRounds} hiệp, +{w.BountyCoin}C); ");
                }
            }
            return sb.ToString().Trim();
        }

        private void AttachWanted(int aiId, string displayName, int victimAiId)
        {
            int dur = Mathf.Max(1, Config.WantedDurationRounds);
            int bounty = Mathf.Max(0, EffectiveWantedKillRewardCoin);

            WantedEntry existing = null;
            for (int i = 0; i < State.WantedList.Count; i++)
            {
                if (State.WantedList[i].AiId == aiId) { existing = State.WantedList[i]; break; }
            }

            if (existing != null)
            {
                existing.RemainingRounds = Mathf.Max(existing.RemainingRounds, dur);
                existing.BountyCoin = bounty;
                existing.BetrayedVictimAiId = victimAiId;
            }
            else
            {
                State.WantedList.Add(new WantedEntry
                {
                    AiId = aiId,
                    DisplayName = displayName ?? $"AI {aiId}",
                    RemainingRounds = dur,
                    BountyCoin = bounty,
                    BetrayedVictimAiId = victimAiId
                });
            }

            EventBus.Instance.Publish(new WantedStatusChangedEvent
            {
                AiId = aiId,
                DisplayName = displayName ?? $"AI {aiId}",
                IsWanted = true,
                RemainingRounds = dur,
                BountyCoin = bounty,
                ClaimedByAiId = -1,
                ClaimedByName = string.Empty
            });
        }

        private void ApplyHonoredBonus(Pact p)
        {
            if (p == null || Config.TrustHonoredDelta <= 0f) return;
            Trust.AdjustTrust(p.AiA, p.AiB, Config.TrustHonoredDelta);
            Trust.AdjustTrust(p.AiB, p.AiA, Config.TrustHonoredDelta);
        }

        private static void PublishPactEvent(Pact p)
        {
            EventBus.Instance.Publish(new DiplomacyPactChangedEvent
            {
                PactId = p.PactId,
                Type = p.Type,
                AiA = p.AiA,
                NameA = p.NameA,
                AiB = p.AiB,
                NameB = p.NameB,
                Status = p.Status,
                IsSecret = p.IsSecret
            });
        }

        private static int CountAlive(IReadOnlyList<HeroUnit> units)
        {
            if (units == null) return 0;
            int alive = 0;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] != null && units[i].IsAlive && !units[i].IsEliminatedThisRound) alive++;
            }
            return alive;
        }

        private static bool IsUnitAlive(IReadOnlyList<HeroUnit> units, int aiId)
        {
            if (units == null) return false;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] != null && units[i].AiId == aiId)
                    return units[i].IsAlive && !units[i].IsEliminatedThisRound;
            }
            return false;
        }
    }
}
