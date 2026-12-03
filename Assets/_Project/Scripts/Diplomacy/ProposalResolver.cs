using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.Chat;
using AIArena.Combat;
using AIArena.Data;
using AIArena.StateMachine;
using UnityEngine;

namespace AIArena.Diplomacy
{
    public readonly struct ProposalOutcome
    {
        public readonly bool Executed;
        public readonly bool Accepted;
        public readonly float AcceptScore;
        public readonly Pact CreatedPact;
        public readonly int ProposerAiId;
        public readonly int TargetAiId;
        public readonly PactType PactType;

        public ProposalOutcome(bool executed, bool accepted, float score, Pact pact, int proposerId, int targetId, PactType type)
        {
            Executed = executed;
            Accepted = accepted;
            AcceptScore = score;
            CreatedPact = pact;
            ProposerAiId = proposerId;
            TargetAiId = targetId;
            PactType = type;
        }
    }

    /// <summary>
    /// Deterministic diplomacy proposal evaluator and runner for both the Pre-Combat Diplomacy Window
    /// (D6 turn order at start of Phase 3) and optional turn-start proposals during Combat.
    /// </summary>
    public static class ProposalResolver
    {
        /// <summary>
        /// Computes deterministic AcceptScore from Trust, common threat/leader, target's low HP,
        /// CivilityMask, past betrayals, proposer Wanted penalty, target StrategicIntent trust delta, and seeded RNG.
        /// </summary>
        public static float ComputeAcceptScore(
            AIAgent proposer,
            AIAgent target,
            PactType type,
            DiplomacyService diplomacy,
            IReadOnlyList<AIAgent> allAgents,
            System.Random rng,
            AIArena.AI.OpponentModel.OpponentModelService opponentModel = null)
        {
            if (proposer == null || target == null || diplomacy == null) return -10f;

            var rec = target.Memory.GetOrCreateOpponent(proposer.AiId);
            float trust = diplomacy.Trust.GetTrust(target.AiId, proposer.AiId);

            // 1. Pairwise Trust (strongest positive/negative driver)
            float score = trust * 0.60f;

            // 2. Common threat: is there a 3rd alive enemy leading in round wins, high HP, or Wanted?
            bool hasCommonThreat = false;
            bool hasMatchPointOrWantedThreat = false;
            if (allAgents != null)
            {
                for (int i = 0; i < allAgents.Count; i++)
                {
                    var third = allAgents[i];
                    if (third == null || third.AiId == proposer.AiId || third.AiId == target.AiId) continue;
                    if (!third.Hero.IsAlive || third.Hero.IsEliminatedThisRound) continue;

                    if (third.Hero.RoundWins >= 2 || diplomacy.IsWanted(third.AiId, out _))
                    {
                        hasCommonThreat = true;
                        hasMatchPointOrWantedThreat = true;
                        break;
                    }
                    if (third.Hero.RoundWins >= 1 || third.Hero.CurrentHp > target.Hero.CurrentHp + 20)
                    {
                        hasCommonThreat = true;
                    }
                }
            }
            if (hasMatchPointOrWantedThreat) score += 0.45f;
            else if (hasCommonThreat) score += 0.30f;

            // 3. Target vulnerability (low HP makes alliances/ceasefires more attractive)
            score += (1f - target.Hero.HpRatio) * 0.35f;

            // 4. Personality & CivilityMask
            score += target.Memory.CivilityMask * 0.22f + (1f - target.Personality.Aggressiveness) * 0.16f;

            // 5. Betrayal scar penalty (victims remember, capped so 20+ section veteran saves stay alive!)
            if (rec.TimesBetrayedMe > 0)
            {
                score -= Mathf.Min(rec.TimesBetrayedMe, 3) * 0.30f;
            }

            // 6. Proposer currently Wanted -> severe reputation penalty
            if (diplomacy.IsWanted(proposer.AiId, out _))
            {
                score -= 0.55f;
            }

            // 7. Temporary StrategicIntent trust delta from Part 1
            score += target.ActiveModifiers.GetTrustDelta(proposer.AiId) * 0.45f;

            // 8. Short Ceasefire is slightly less risky to accept than full Alliance
            if (type == PactType.Ceasefire) score += 0.10f;

            // 8b. Part 3 Opponent Modeling penalty for habitual betrayers (-w * pBetray)
            if (opponentModel != null)
            {
                score -= opponentModel.GetDiplomacyAcceptPenalty(target.AiId, proposer.AiId);
            }

            // 9. Small deterministic seeded variance
            if (rng != null)
            {
                score += (float)(rng.NextDouble() * 0.18 - 0.09);
            }

            return score;
        }

        public static ProposalOutcome TryProcessProposal(
            AIAgent proposer,
            AIAgent target,
            PactType type,
            DiplomacyService diplomacy,
            IReadOnlyList<AIAgent> allAgents,
            IReadOnlyList<HeroUnit> allUnits,
            int currentTurn,
            System.Random rng,
            bool isSecret = false,
            AIArena.AI.OpponentModel.OpponentModelService opponentModel = null)
        {
            if (proposer == null || target == null || diplomacy == null || !diplomacy.IsEnabled)
                return default;

            // Enforce max 1 proposal per AI per turn + no spamming a target who already declined this round
            if (diplomacy.IsTurn1PactBlockedNow && currentTurn <= 1) return default;
            if (diplomacy.HasProposedThisTurn(proposer.AiId)) return default;
            if (diplomacy.WasRejectedThisRound(proposer.AiId, target.AiId)) return default;
            if (!diplomacy.CanCreatePact(proposer.AiId, target.AiId, type, allUnits)) return default;

            diplomacy.MarkProposedThisTurn(proposer.AiId);

            float acceptScore = ComputeAcceptScore(proposer, target, type, diplomacy, allAgents, rng, opponentModel);
            float threshold = diplomacy.Config != null ? diplomacy.Config.AcceptThreshold : 0.12f;
            bool accepted = acceptScore >= threshold;

            Pact created = null;
            if (accepted)
            {
                created = diplomacy.CreatePact(
                    proposer.AiId, proposer.DisplayName,
                    target.AiId, target.DisplayName,
                    type, currentTurn, isSecret);
            }
            else
            {
                diplomacy.MarkRejectedThisRound(proposer.AiId, target.AiId);
                opponentModel?.ObservePublicProposalOutcome(proposer.AiId, target.AiId, accepted: false, isSecret: isSecret);
            }

            return new ProposalOutcome(true, accepted, acceptScore, created, proposer.AiId, target.AiId, type);
        }

        /// <summary>
        /// Picks a valid diplomatic proposal for an agent from their StrategicIntent.diplomacy.propose list.
        /// </summary>
        public static bool TryExtractProposalFromIntent(
            AIAgent proposer,
            DiplomacyService diplomacy,
            IReadOnlyList<AIAgent> allAgents,
            IReadOnlyList<HeroUnit> allUnits,
            out AIAgent target,
            out PactType type)
        {
            target = null;
            type = PactType.Alliance;
            if (proposer == null || diplomacy == null || !diplomacy.IsEnabled) return false;
            var dip = proposer.ActiveIntent?.diplomacy;
            if (dip == null || dip.propose == null || dip.propose.Count == 0) return false;

            for (int i = 0; i < dip.propose.Count; i++)
            {
                var prop = dip.propose[i];
                if (prop == null || prop.targetAiId < 0 || prop.targetAiId == proposer.AiId) continue;

                PactType pType = string.Equals(prop.type, "Ceasefire", StringComparison.OrdinalIgnoreCase)
                    ? PactType.Ceasefire
                    : PactType.Alliance;

                if (diplomacy.WasRejectedThisRound(proposer.AiId, prop.targetAiId)) continue;
                if (!diplomacy.CanCreatePact(proposer.AiId, prop.targetAiId, pType, allUnits)) continue;

                for (int j = 0; j < allAgents.Count; j++)
                {
                    if (allAgents[j].AiId == prop.targetAiId && allAgents[j].Hero.IsAlive && !allAgents[j].Hero.IsEliminatedThisRound)
                    {
                        target = allAgents[j];
                        type = pType;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Runs the Pre-Combat Diplomacy Window at the start of Phase 3 in fixed D6 turn order.
        /// Returns the number of proposals executed (accepted or rejected).
        /// </summary>
        public static int RunPreCombatDiplomacyWindow(
            DiplomacyService diplomacy,
            int[] turnOrder,
            IReadOnlyList<AIAgent> allAgents,
            IReadOnlyList<HeroUnit> allUnits,
            System.Random rng,
            bool postChat = false,
            AIArena.AI.OpponentModel.OpponentModelService opponentModel = null)
        {
            if (diplomacy == null || !diplomacy.IsEnabled || turnOrder == null || allAgents == null) return 0;

            diplomacy.ClearProposalTurnFlags();
            int proposalsProcessed = 0;

            for (int i = 0; i < turnOrder.Length; i++)
            {
                AIAgent proposer = FindAgent(allAgents, turnOrder[i]);
                if (proposer == null || !proposer.Hero.IsAlive || proposer.Hero.IsEliminatedThisRound) continue;

                if (!TryExtractProposalFromIntent(proposer, diplomacy, allAgents, allUnits, out AIAgent target, out PactType pType))
                    continue;

                var outcome = TryProcessProposal(proposer, target, pType, diplomacy, allAgents, allUnits, currentTurn: 0, rng, isSecret: false, opponentModel: opponentModel);
                if (!outcome.Executed) continue;

                proposalsProcessed++;
                if (postChat && ChatManager.HasInstance)
                {
                    AnnounceProposalInChat(proposer, target, pType, outcome.Accepted);
                }
            }

            return proposalsProcessed;
        }

        /// <summary>
        /// Optional turn-start proposal check during Phase 3 Combat (max 1 proposal/AI/turn).
        /// </summary>
        public static ProposalOutcome TryRunTurnStartProposal(
            DiplomacyService diplomacy,
            AIAgent actor,
            IReadOnlyList<AIAgent> allAgents,
            IReadOnlyList<HeroUnit> allUnits,
            int currentTurn,
            System.Random rng,
            bool postChat = false,
            AIArena.AI.OpponentModel.OpponentModelService opponentModel = null)
        {
            if (diplomacy == null || !diplomacy.IsEnabled || actor == null || !actor.Hero.IsAlive) return default;
            if (diplomacy.HasProposedThisTurn(actor.AiId)) return default;
            if (!TryExtractProposalFromIntent(actor, diplomacy, allAgents, allUnits, out AIAgent target, out PactType pType))
                return default;

            var outcome = TryProcessProposal(actor, target, pType, diplomacy, allAgents, allUnits, currentTurn, rng, isSecret: false, opponentModel: opponentModel);
            if (outcome.Executed && postChat && ChatManager.HasInstance)
            {
                AnnounceProposalInChat(actor, target, pType, outcome.Accepted);
            }
            return outcome;
        }

        private static void AnnounceProposalInChat(AIAgent proposer, AIAgent target, PactType type, bool accepted)
        {
            string pactVi = type == PactType.Alliance ? "Liên minh" : "Đình chiến";
            string offerLine = type == PactType.Alliance
                ? $"{target.DisplayName}, hiệp này bắt tay Liên minh với tôi đánh kẻ mạnh trước không?"
                : $"{target.DisplayName}, tạm Đình chiến vài lượt đi, đánh nhau sớm chỉ lợi đứa khác.";

            ChatManager.Instance.PostRawMessage(
                ChatManager.PublicChannelId,
                proposer.AiId, proposer.DisplayName, proposer.Personality.ThemeColor,
                offerLine);

            string replyLine = accepted
                ? $"Được thôi {proposer.DisplayName}, chốt {pactVi}! Đừng có giở trò sau lưng tôi đấy."
                : $"Không rảnh đâu {proposer.DisplayName}, tôi không tin lời {pactVi} của bạn.";

            ChatManager.Instance.PostRawMessage(
                ChatManager.PublicChannelId,
                target.AiId, target.DisplayName, target.Personality.ThemeColor,
                replyLine);
        }

        private static AIAgent FindAgent(IReadOnlyList<AIAgent> agents, int aiId)
        {
            for (int i = 0; i < agents.Count; i++)
            {
                if (agents[i].AiId == aiId) return agents[i];
            }
            return null;
        }
    }
}
