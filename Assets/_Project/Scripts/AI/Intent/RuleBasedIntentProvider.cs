using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIArena.Chat;
using AIArena.Data;
using AIArena.StateMachine;
using UnityEngine;

namespace AIArena.AI.Intent
{
    /// <summary>
    /// 100% deterministic, zero-network StrategicIntent generator built from AI personality,
    /// AIMemoryStore grudges/trust/weights, and live match state. Serves as both Offline mode
    /// and instant fallback whenever an LLM request times out, fails, or returns malformed JSON.
    /// </summary>
    public sealed class RuleBasedIntentProvider : IIntentProvider
    {
        public Task<StrategicIntent> RequestIntentAsync(AIAgent agent, IntentContext ctx, CancellationToken ct)
        {
            return Task.FromResult(BuildDeterministicIntent(agent, ctx));
        }

        public StrategicIntent BuildDeterministicIntent(AIAgent agent, IntentContext ctx)
        {
            if (agent == null || ctx == null) return StrategicIntent.CreateNeutral();

            var p = agent.Personality;
            var mem = agent.Memory;
            var h = agent.Hero;
            var rng = ctx.Rng ?? new System.Random(agent.AiId * 997 + ctx.SectionNumber * 31 + ctx.RoundNumber * 7);

            var intent = StrategicIntent.CreateNeutral(ctx.RoundNumber);
            intent.Source = IntentSource.RuleBased;

            // 1. Score alive opponents for target priority [-1..1] and temporary trust delta [-0.5..0.5]
            var scoredTargets = new List<(AIAgent other, float prio, float trustDelta)>(3);
            bool finalRoundThreat = false;
            int aliveOpponents = 0;

            if (ctx.AllAgents != null)
            {
                for (int i = 0; i < ctx.AllAgents.Count; i++)
                {
                    var other = ctx.AllAgents[i];
                    if (other == null || other.AiId == agent.AiId || other.Hero.IsEliminatedThisRound) continue;
                    aliveOpponents++;
                    if (other.Hero.RoundWins >= ctx.RoundsToWinSection - 1) finalRoundThreat = true;

                    var rec = mem.GetOrCreateOpponent(other.AiId);

                    // Revenge & grudge score from real history
                    float grudge = rec.TimesBetrayedMe * 0.34f
                                   + rec.TimesFocusedMe * 0.08f
                                   + Mathf.Max(0f, -rec.TrustScore) * 0.55f;

                    // Leader pressure & Wanted bounty pressure
                    float leaderScore = other.Hero.RoundWins * 0.28f + rec.EstimatedThreat * 0.16f;
                    if (ctx.WantedAiId == other.AiId) leaderScore += 0.35f;

                    // Friendly restraint (negative priority -> avoid hitting / prefer protecting)
                    float friendly = Mathf.Max(0f, rec.TrustScore) * (0.45f + mem.CivilityMask * 0.25f);

                    // Part 3 Opponent Modeling signal (avoid provoking known grudgers; focus stalkers & betrayers)
                    float modelTargetBoost = 0f;
                    if (ctx.OpponentModel != null && ctx.OpponentModel.IsEnabled)
                    {
                        var om = ctx.OpponentModel.GetModel(agent.AiId, other.AiId);
                        float conf = om.GetOverallCombatConfidence(ctx.OpponentModel.Config.ConfidenceK);
                        float trust = om.ComputeModelTrust(ctx.OpponentModel.Config.MinPredictionsForTrust, ctx.OpponentModel.Config.TrustSaturationSkill);
                        if (conf >= ctx.OpponentModel.Config.MinConfidenceToAct && trust > 0.25f)
                        {
                            float pHitMe = om.GetMean(OpponentModel.OpponentFeature.HitMe, 0.33f);
                            float pBetray = om.GetMean(OpponentModel.OpponentFeature.Betray, 0.20f);
                            float pRev = om.GetMean(OpponentModel.OpponentFeature.Revenge, 0.33f);
                            float pLow = om.GetMean(OpponentModel.OpponentFeature.HitLowestHp, 0.33f);
                            modelTargetBoost = ((pHitMe - 0.33f) * 0.45f + Mathf.Max(0f, pBetray - 0.35f) * 0.40f + Mathf.Max(0f, pLow - 0.55f) * 0.45f) * conf * trust;
                            if (pRev > 0.58f) modelTargetBoost -= (pRev - 0.35f) * 0.95f * conf * trust;
                        }
                    }

                    float jitter = (float)(rng.NextDouble() * 0.20 - 0.10);
                    float rawPrio = grudge + leaderScore + modelTargetBoost - friendly + jitter;
                    float prio = Mathf.Clamp(rawPrio, -0.85f, 0.95f);

                    float trustDelta = 0f;
                    if (rec.TimesBetrayedMe > 0 || ctx.WantedAiId == other.AiId)
                        trustDelta = -Mathf.Clamp(0.15f + rec.TimesBetrayedMe * 0.08f, 0.10f, 0.45f);
                    else if (rec.TrustScore > 0.35f && other.Hero.RoundWins < ctx.RoundsToWinSection - 1)
                        trustDelta = Mathf.Clamp(0.12f + (1f - p.Aggressiveness) * 0.12f, 0.05f, 0.35f);

                    scoredTargets.Add((other, prio, trustDelta));
                }
            }

            // Sort descending by priority so primary target is index 0
            scoredTargets.Sort((a, b) => b.prio.CompareTo(a.prio));
            for (int i = 0; i < scoredTargets.Count && i < 3; i++)
            {
                var item = scoredTargets[i];
                intent.targets.Add(new IntentTargetEntry
                {
                    name = item.other.DisplayName,
                    targetAiId = item.other.AiId,
                    priority = item.prio
                });
                if (Mathf.Abs(item.trustDelta) >= 0.05f)
                {
                    intent.trust.Add(new IntentTrustEntry
                    {
                        name = item.other.DisplayName,
                        targetAiId = item.other.AiId,
                        delta = item.trustDelta
                    });
                }
            }

            // 2. Aggression, Caution, Greed from personality + vitals + coin + active Season Rules (SPEC 4.4)
            float aggr = p.Aggressiveness * 0.65f + Mathf.Clamp01((mem.Weights.AggressionWeight - 0.5f) * 0.5f) * 0.35f;
            if (h.ClassType == HeroClassType.Warrior || h.ClassType == HeroClassType.Archer) aggr += 0.08f;
            if (finalRoundThreat) aggr += 0.10f;
            if (ctx.RuleModifiers != null && ctx.RuleModifiers.HasActiveModifiers)
            {
                if (ctx.RuleModifiers.HasActiveTag(RuleModifierTags.Aggressive)) aggr += 0.08f;
                if (ctx.RuleModifiers.HasActiveTag(RuleModifierTags.Defensive)) aggr -= 0.06f;
            }
            intent.aggression = Mathf.Clamp01(aggr + (float)(rng.NextDouble() * 0.12 - 0.06));

            float caution = (1f - p.Aggressiveness) * 0.45f + (1f - h.HpRatio) * 0.35f + mem.CivilityMask * 0.15f;
            if (h.ClassType == HeroClassType.Mage || h.ClassType == HeroClassType.Paladin) caution += 0.10f;
            if (ctx.OpponentModel != null && ctx.OpponentModel.IsEnabled && ctx.AllAgents != null)
            {
                // Raise caution slightly if an opponent is known to hunt lowest-HP / focus us
                for (int i = 0; i < ctx.AllAgents.Count; i++)
                {
                    var o = ctx.AllAgents[i];
                    if (o == null || o.AiId == agent.AiId) continue;
                    var om = ctx.OpponentModel.GetModel(agent.AiId, o.AiId);
                    if (om.GetConfidence(OpponentModel.OpponentFeature.HitMe, ctx.OpponentModel.Config.ConfidenceK) >= ctx.OpponentModel.Config.MinConfidenceToAct
                        && om.GetMean(OpponentModel.OpponentFeature.HitMe, 0.33f) > 0.55f)
                    {
                        caution += 0.08f;
                    }
                }
            }
            intent.caution = Mathf.Clamp01(caution + (float)(rng.NextDouble() * 0.12 - 0.06));

            float greed = p.Greediness * 0.65f + (h.Wallet.Coin <= 10 ? 0.22f : -0.05f);
            if (finalRoundThreat) greed -= 0.30f; // Spend to survive if someone is on match point!
            intent.greed = Mathf.Clamp01(greed + (float)(rng.NextDouble() * 0.10 - 0.05));

            // 3. Bluff flag (schemers/deceptive AIs hide true target once polite mask erodes)
            intent.bluff = !agent.IsUsingPoliteMask &&
                           scoredTargets.Count >= 2 &&
                           rng.NextDouble() < (p.DeceptionTendency * 0.55f);

            // 4. Optional Diplomacy block (Part 2) when enabled
            if (ctx.IncludeDiplomacySchema && aliveOpponents >= 2 && !ctx.IsOnPactCooldown && scoredTargets.Count >= 2)
            {
                BuildRuleBasedDiplomacy(agent, ctx, scoredTargets, intent, rng);
            }

            // 5. Concise Vietnamese plan_summary, public_line, inner_thought (reusing existing dialogue style)
            AIAgent primaryTarget = scoredTargets.Count > 0 ? scoredTargets[0].other : null;
            AIAgent safestOther = scoredTargets.Count > 1 ? scoredTargets[scoredTargets.Count - 1].other : null;

            intent.plan_summary = BuildPlanSummaryVi(intent, primaryTarget, safestOther);
            PopulateOfflineLines(agent, ctx, intent, primaryTarget, safestOther, rng);

            return IntentValidator.SanitizeInPlace(intent, agent.AiId, ctx.KnownSlots, ctx.Config, IntentSource.RuleBased);
        }

        private static void BuildRuleBasedDiplomacy(
            AIAgent agent,
            IntentContext ctx,
            List<(AIAgent other, float prio, float trustDelta)> scoredTargets,
            StrategicIntent intent,
            System.Random rng)
        {
            var p = agent.Personality;
            var mem = agent.Memory;

            // Most threatening enemy is index 0; best candidate partner is lowest-priority alive opponent
            var topThreat = scoredTargets[0];
            var partnerCandidate = scoredTargets[scoredTargets.Count - 1];
            if (partnerCandidate.other.AiId == topThreat.other.AiId) return;

            var partnerRec = mem.GetOrCreateOpponent(partnerCandidate.other.AiId);
            bool hasCommonThreat = topThreat.prio >= 0.30f || topThreat.other.Hero.RoundWins >= 1 || ctx.WantedAiId == topThreat.other.AiId;
            float minTrustForProposal = hasCommonThreat ? -0.85f : -0.45f;
            if (partnerRec.TrustScore < minTrustForProposal) return;
            float proposeChance = 0.24f
                                  + (hasCommonThreat ? 0.30f : 0f)
                                  + Mathf.Max(0f, partnerRec.TrustScore) * 0.22f
                                  + p.DeceptionTendency * 0.14f
                                  + (1f - p.Aggressiveness) * 0.12f;

            bool rulesActive = ctx.RuleModifiers != null && ctx.RuleModifiers.HasActiveModifiers;
            if (rulesActive && ctx.RuleModifiers.GetFocusFireBonus(1f) > 1.35f)
            {
                proposeChance += 0.16f; // Mùa Liên Thủ encourages forming alliances
            }

            if (rng.NextDouble() > Mathf.Clamp(proposeChance, 0.10f, 0.92f)) return;

            bool allianceAllowed = !rulesActive || ctx.RuleModifiers.IsAllianceEnabled();
            string pactType = (allianceAllowed && (hasCommonThreat || rng.NextDouble() < 0.62)) ? "Alliance" : "Ceasefire";
            string trigger = PickBetrayTrigger(agent, partnerRec, ctx.RuleModifiers, rng);

            intent.diplomacy = new IntentDiplomacyBlock
            {
                propose = new List<IntentDiplomacyProposal>
                {
                    new()
                    {
                        to = partnerCandidate.other.DisplayName,
                        targetAiId = partnerCandidate.other.AiId,
                        type = pactType
                    }
                },
                betray_plan = new IntentBetrayPlan
                {
                    target = partnerCandidate.other.DisplayName,
                    targetAiId = partnerCandidate.other.AiId,
                    trigger = trigger
                }
            };
        }

        private static string PickBetrayTrigger(AIAgent agent, OpponentRecord partnerRec, Seasons.RuleModifierService rules, System.Random rng)
        {
            var p = agent.Personality;
            bool highBackstabRule = rules != null && rules.HasActiveModifiers && rules.GetBackstabBonus(1f) > 1.25f;
            bool lowBackstabRule = rules != null && rules.HasActiveModifiers && rules.GetBackstabBonus(1f) < 0.75f;

            // SPEC 4.4: Under Mùa Phản Trắc (BackstabBonus x1.5), even cautious AIs lean toward opportunistic betrayal!
            if (highBackstabRule && rng.NextDouble() < 0.55 + p.DeceptionTendency * 0.30)
            {
                return "opportunistic";
            }

            if (agent.IsUsingPoliteMask && p.DeceptionTendency < 0.55f && !highBackstabRule) return "never";

            double roll = rng.NextDouble();
            float schemerBias = p.DeceptionTendency * 0.55f + p.Greediness * 0.25f - Mathf.Max(0f, partnerRec.TrustScore) * 0.25f;
            if (lowBackstabRule) schemerBias *= 0.45f; // Mùa Liên Thủ discourages backstabbing!

            if (roll < schemerBias * 0.55f) return "opportunistic";
            if (roll < schemerBias * 0.90f) return "when_enemy_low";
            if (roll < schemerBias + 0.25f) return "when_2_left";
            return "never";
        }

        private static string BuildPlanSummaryVi(StrategicIntent intent, AIAgent primary, AIAgent safest)
        {
            string targetPart = primary != null
                ? (intent.aggression >= 0.60f ? $"Dồn {primary.DisplayName} sớm" : $"Nhắm {primary.DisplayName}")
                : "Quan sát thế trận";

            string secondPart;
            if (intent.greed >= 0.66f)
                secondPart = "tích Coin mua đồ mạnh";
            else if (intent.caution >= 0.62f)
                secondPart = "giữ máu phòng thủ chắc";
            else if (safest != null && intent.GetPriorityForTarget(safest.AiId) < -0.15f)
                secondPart = $"tạm tránh đụng {safest.DisplayName}";
            else
                secondPart = "đánh chủ động lấy lợi thế";

            return $"{targetPart}, {secondPart}.";
        }

        private static void PopulateOfflineLines(
            AIAgent agent,
            IntentContext ctx,
            StrategicIntent intent,
            AIAgent primary,
            AIAgent safest,
            System.Random rng)
        {
            // Reuse existing offline dialogue bank / templates when available, shaped by bluff & intent!
            AIAgent spokenTarget = (intent.bluff && safest != null) ? safest : primary;
            string tName = spokenTarget != null ? spokenTarget.DisplayName : "mọi người";
            string realName = primary != null ? primary.DisplayName : "đối thủ";

            if (intent.bluff && safest != null && primary != null)
            {
                intent.public_line = agent.Personality.PersonalityType switch
                {
                    AIPersonalityType.ConfidentSchemer => $"{tName} coi chừng đấy, hiệp này tôi nhắm bạn trước.",
                    AIPersonalityType.GreedyStubborn => $"Hiệp này tôi chỉ lo giữ đồ thôi, không kiếm chuyện với {realName} đâu.",
                    _ => $"Hòa bình với {realName} nhé, tôi quay sang thử sức với {tName} đây."
                };
                intent.inner_thought = $"Nói vậy cho {realName} chủ quan thôi — mục tiêu thật sự của mình là {realName}.";
                return;
            }

            if (ctx.OfflineDialogueBank != null && primary != null)
            {
                ChatIntentType chatIntent = (intent.caution >= 0.65f && primary.Hero.RoundWins >= 1)
                    ? ChatIntentType.CombatAlliance
                    : ChatIntentType.CombatTaunt;
                string picked = ctx.OfflineDialogueBank.PickLine(agent.Personality.PersonalityType, chatIntent, agent.IsUsingPoliteMask, rng);
                if (!string.IsNullOrWhiteSpace(picked))
                {
                    intent.public_line = picked
                        .Replace("{target}", tName)
                        .Replace("{class}", SectionController.GetClassNameVi(agent.Hero.ClassType))
                        .Replace("{wins}", primary.Hero.RoundWins.ToString());
                }
            }

            if (string.IsNullOrWhiteSpace(intent.public_line))
            {
                intent.public_line = intent.greed >= 0.68f
                    ? $"Hiệp {Mathf.Max(1, ctx.RoundNumber)} này tôi tập trung tích tiền đã, ai đừng cản đường."
                    : (primary != null
                        ? $"Hiệp này tôi để mắt tới {tName} trước đấy."
                        : "Vào hiệp mới rồi, xem ai giữ được cái đầu lạnh.");
            }

            intent.inner_thought = primary != null
                ? $"Kế hoạch hiệp này: {intent.plan_summary}"
                : "Giữ nhịp trận và chờ cơ hội thuận lợi nhất.";
        }
    }
}
