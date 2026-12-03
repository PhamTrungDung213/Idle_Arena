using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.AI.OpponentModel;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Economy;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace AIArena.Tests
{
    /// <summary>
    /// Complete SPEC Part 3 verification suite (5 fixed-policy test bots + all 11 required test cases):
    /// Convergence, Zero Private Leak, Decay/OnRuleChange/SampleCap, Self-Calibration, Bounded Influence,
    /// Directional Reactions, Determinism, Save/Load + Migration, 200-round "AI Smarter" Learning Curve,
    /// 4-AI Balance Parity, and Performance.
    /// </summary>
    public sealed class OpponentModelingTests
    {
        private OpponentModelConfigSO _cfg;

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<OpponentModelConfigSO>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_cfg != null) UnityEngine.Object.DestroyImmediate(_cfg);
        }

        private static GameDatabaseConfig LoadDb()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            Assert.Greater(guids.Length, 0);
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        // =====================================================================
        // FIVE FIXED-POLICY TEST BOTS (TEST ASSEMBLY ONLY — SPEC 3.10)
        // =====================================================================

        private enum FixedPolicyKind { None, LowestHpHunter, LeaderBasher, Grudger, Backstabber, Liar }

        private static CombatActionCommand ExecuteFixedPolicyBot(FixedPolicyKind kind, HeadlessSimContext ctx, AIAgent bot)
        {
            if (kind == FixedPolicyKind.None) return null;
            var alive = new List<HeroUnit>(3);
            for (int i = 0; i < ctx.Heroes.Count; i++)
            {
                if (ctx.Heroes[i].AiId != bot.AiId && ctx.Heroes[i].IsAlive) alive.Add(ctx.Heroes[i]);
            }
            if (alive.Count == 0) return null;

            HeroUnit chosen = alive[0];
            if (kind == FixedPolicyKind.LowestHpHunter)
            {
                for (int i = 1; i < alive.Count; i++)
                    if (alive[i].HpRatio < chosen.HpRatio) chosen = alive[i];
            }
            else if (kind == FixedPolicyKind.LeaderBasher)
            {
                float best = float.MinValue;
                for (int i = 0; i < alive.Count; i++)
                {
                    float s = alive[i].RoundWins * 100f + alive[i].CurrentHp;
                    if (s > best) { best = s; chosen = alive[i]; }
                }
            }
            else if (kind == FixedPolicyKind.Grudger)
            {
                int attacker = ctx.LastAttackerOf[bot.AiId];
                HeroUnit revenge = alive.Find(u => u.AiId == attacker);
                chosen = revenge ?? alive[0];
            }
            else if (kind == FixedPolicyKind.Backstabber)
            {
                // Always betrays active alliance partner when 3 are alive!
                if (alive.Count == 2 && ctx.Diplomacy != null && ctx.Diplomacy.HasActiveAlliance(bot.AiId, out int allyId))
                {
                    HeroUnit ally = alive.Find(u => u.AiId == allyId);
                    if (ally != null) chosen = ally;
                }
            }

            // Pick strongest single-target strike against chosen so bot plays legal combat actions cleanly
            var candidates = bot.Hero.Behavior.GetAvailableActions(bot.Hero, alive);
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (c.ActionType != CombatActionType.BasicAttack &&
                    c.ActionType != CombatActionType.PaladinRaiseShield &&
                    c.ActionType != CombatActionType.MageHealTarget &&
                    c.TargetAiIds != null && c.TargetAiIds.Count == 1 && c.TargetAiIds[0] == chosen.AiId)
                {
                    return c;
                }
            }
            return CombatActionCommand.CreateBasicAttack(bot.AiId, chosen.AiId);
        }

        // =====================================================================
        // 1. CONVERGENCE FOR ALL 5 FIXED-POLICY BOTS + MONOTONIC CONFIDENCE
        // =====================================================================

        [Test]
        public void Test01_Convergence_FixedPolicyBots_EstimatesConvergeAndConfidenceMonotonic()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var mem = new AIMemoryStore(db.Personalities, false);
            var dip = new DiplomacyService(db.DiplomacyConfig, mem);
            var heroes = new List<HeroUnit>(4);
            for (int i = 0; i < 4; i++)
            {
                var h = new HeroUnit(i, db.Personalities[i].DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, db.GetClassConfig((HeroClassType)(i + 1)));
                h.PrepareForRound();
                heroes.Add(h);
            }

            using var svc = new OpponentModelService(_cfg, mem, localBus, () => heroes, () => dip);

            // Feed LowestHpHunter (AI 1) hitting lowest HP unit (AI 3 at 20% HP) 12 times
            heroes[3].ApplyRawHpDamage(Mathf.RoundToInt(heroes[3].MaxHp * 0.78f));
            float prevConf = 0f;
            for (int step = 0; step < 12; step++)
            {
                localBus.Publish(new CombatActionExecutedEvent
                {
                    ActorAiId = 1, TargetAiIds = new[] { 3 }, ActionType = CombatActionType.BasicAttack, Description = "hit low"
                });
                float conf = svc.GetModel(0, 1).GetConfidence(OpponentFeature.HitLowestHp, _cfg.ConfidenceK);
                Assert.GreaterOrEqual(conf, prevConf, "Confidence must increase monotonically with sample count.");
                prevConf = conf;
            }
            Assert.Greater(svc.GetModel(0, 1).GetMean(OpponentFeature.HitLowestHp), 0.90f, "LowestHpHunter must converge >0.90.");

            // Feed LeaderBasher (AI 2) hitting leader (AI 0 with 2 round wins) 10 times
            heroes[0].RoundWins = 2;
            for (int step = 0; step < 10; step++)
            {
                localBus.Publish(new CombatActionExecutedEvent
                {
                    ActorAiId = 2, TargetAiIds = new[] { 0 }, ActionType = CombatActionType.BasicAttack, Description = "hit leader"
                });
            }
            Assert.Greater(svc.GetModel(3, 2).GetMean(OpponentFeature.HitLeader), 0.90f, "LeaderBasher must converge >0.90.");

            // Feed Grudger (AI 3) always retaliating against last attacker (AI 0)
            for (int step = 0; step < 10; step++)
            {
                localBus.Publish(new CombatActionExecutedEvent
                {
                    ActorAiId = 0, TargetAiIds = new[] { 3 }, ActionType = CombatActionType.BasicAttack, Description = "poke grudger"
                });
                localBus.Publish(new CombatActionExecutedEvent
                {
                    ActorAiId = 3, TargetAiIds = new[] { 0 }, ActionType = CombatActionType.BasicAttack, Description = "grudge hit"
                });
            }
            Assert.Greater(svc.GetModel(2, 3).GetMean(OpponentFeature.Revenge), 0.90f, "Grudger must converge >0.90.");

            // Feed Backstabber (AI 1) betraying with 3 alive (AI 2 dead)
            heroes[2].ApplyRawHpDamage(9999);
            for (int step = 0; step < 6; step++)
            {
                localBus.Publish(new DiplomacyBetrayalEvent
                {
                    BetrayerAiId = 1, BetrayerName = "Cọc", VictimAiId = 0, VictimName = "Bíp",
                    BrokenPactType = PactType.Alliance, IsSecret = false
                });
            }
            Assert.Greater(svc.GetModel(3, 1).GetMean(OpponentFeature.Betray), 0.90f, "Backstabber Betray must converge >0.90.");
            Assert.Greater(svc.GetModel(3, 1).GetMean(OpponentFeature.BetrayWhen3Alive), 0.90f, "Backstabber 3-alive context must converge.");

            // Feed Liar (AI 2) with revealed trade scams
            for (int step = 0; step < 8; step++)
            {
                localBus.Publish(new TradeResolvedEvent
                {
                    InitiatorAiId = 2, TargetAiId = 0, Accepted = true, WasDeception = true, DeceptionRevealed = true
                });
            }
            Assert.Greater(svc.GetModel(3, 2).GetMean(OpponentFeature.Deceive), 0.90f, "Liar revealed scams must converge >0.90.");
        }

        // =====================================================================
        // 2. ZERO PRIVATE INFORMATION LEAKAGE (SPEC 3.3 & 3.10 #2)
        // =====================================================================

        [Test]
        public void Test02_NoPrivateLeak_ThoughtsBluffAndHiddenTradeDeceptionNeverAlterObserverModel()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var mem = new AIMemoryStore(db.Personalities, false);
            var heroes = new List<HeroUnit>(4);
            var agents = new List<AIAgent>(4);
            var eval = new CpuUtilityEvaluator();
            for (int i = 0; i < 4; i++)
            {
                var p = db.Personalities[i];
                var h = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, db.GetClassConfig((HeroClassType)(i + 1)));
                h.PrepareForRound();
                heroes.Add(h);
                agents.Add(new AIAgent(p, h, mem.GetProfile(i), eval));
            }

            using var svc = new OpponentModelService(_cfg, mem, localBus, () => heroes);

            float deceiveBefore = svc.GetModel(0, 1).GetSamples(OpponentFeature.Deceive);
            float betrayBefore = svc.GetModel(0, 1).GetSamples(OpponentFeature.Betray);
            float hitMeBefore = svc.GetModel(0, 1).GetSamples(OpponentFeature.HitMe);

            // Mutate AI 1's PRIVATE thoughts, PRIVATE bluffing StrategicIntent, and fire UN-REVEALED rejected scam + SECRET pact!
            agents[1].Memory.RecordThought("Ta sẽ phản bội Bíp và lừa cả bàn!");
            agents[1].ApplyStrategicIntent(new StrategicIntent
            {
                bluff = true,
                inner_thought = "Đâm sau lưng Bíp lượt 2!",
                plan_summary = "Lừa dối hoàn toàn",
                Source = IntentSource.RuleBased
            }, db.IntentConfig);

            localBus.Publish(new TradeResolvedEvent
            {
                InitiatorAiId = 1, TargetAiId = 2, Accepted = false,
                WasDeception = true, DeceptionRevealed = false // HIDDEN scam!
            });
            localBus.Publish(new DiplomacyPactChangedEvent
            {
                AiA = 1, AiB = 2, Status = PactStatus.Active, IsSecret = true // SECRET pact!
            });

            Assert.AreEqual(deceiveBefore, svc.GetModel(0, 1).GetSamples(OpponentFeature.Deceive), 0.0001f,
                "Un-revealed trade deception must NEVER leak into observer Deceive model.");
            Assert.AreEqual(betrayBefore, svc.GetModel(0, 1).GetSamples(OpponentFeature.Betray), 0.0001f);
            Assert.AreEqual(hitMeBefore, svc.GetModel(0, 1).GetSamples(OpponentFeature.HitMe), 0.0001f);
            Assert.AreEqual(0f, svc.GetModel(0, 1).GetSamples(OpponentFeature.ProposePact), 0.0001f,
                "Secret pact must NOT leak to third-party observer.");

            // Once deception IS revealed, observer learns cleanly!
            localBus.Publish(new TradeResolvedEvent
            {
                InitiatorAiId = 1, TargetAiId = 2, Accepted = true,
                WasDeception = true, DeceptionRevealed = true
            });
            Assert.Greater(svc.GetModel(0, 1).GetSamples(OpponentFeature.Deceive), deceiveBefore,
                "Revealed scam must be learned cleanly.");
        }

        // =====================================================================
        // 3. DECAY, ONRULECHANGE HOOK & SAMPLE CAP (SPEC 3.8 & 3.10 #3)
        // =====================================================================

        [Test]
        public void Test03_Decay_OnRuleChange_AndSampleCap_WorkAccurately()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var mem = new AIMemoryStore(db.Personalities, false);
            using var svc = new OpponentModelService(_cfg, mem, localBus);

            var m = svc.GetModel(0, 1);
            for (int i = 0; i < 200; i++) m.Observe(OpponentFeature.HitLowestHp, true, _cfg.MaxEffectiveSamples);

            Assert.LessOrEqual(m.GetSamples(OpponentFeature.HitLowestHp), _cfg.MaxEffectiveSamples + 0.01f,
                "Effective samples must never exceed MaxEffectiveSamples.");

            float beforeRoundDecay = m.GetSamples(OpponentFeature.HitLowestHp);
            svc.OnRoundEnded();
            Assert.AreEqual(beforeRoundDecay * _cfg.ModelDecayPerHiep, m.GetSamples(OpponentFeature.HitLowestHp), 0.05f,
                "OnRoundEnded must decay samples by ModelDecayPerHiep.");

            float beforeRuleChange = m.GetSamples(OpponentFeature.HitLowestHp);
            svc.OnRuleChange(0.5f);
            Assert.AreEqual(beforeRuleChange * 0.5f, m.GetSamples(OpponentFeature.HitLowestHp), 0.05f,
                "OnRuleChange(0.5) must halve effective samples and reduce confidence.");
        }

        // =====================================================================
        // 4. SELF-CALIBRATION: RANDOM OPPONENT -> TRUST ~0, FIXED BOT -> HIGH TRUST
        // =====================================================================

        [Test]
        public void Test04_SelfCalibration_RandomOpponentZeroTrust_FixedBotHighTrust()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var mem = new AIMemoryStore(db.Personalities, false);
            var heroes = new List<HeroUnit>(4);
            for (int i = 0; i < 4; i++)
            {
                var h = new HeroUnit(i, db.Personalities[i].DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, db.GetClassConfig((HeroClassType)(i + 1)));
                h.PrepareForRound();
                heroes.Add(h);
            }
            // Make AI 3 clearly lowest HP
            heroes[3].ApplyRawHpDamage(Mathf.RoundToInt(heroes[3].MaxHp * 0.75f));

            using var svc = new OpponentModelService(_cfg, mem, localBus, () => heroes);
            var rng = new System.Random(12345);

            // AI 1 = LowestHpHunter (always hits AI 3); AI 2 = Uniform Random (hits 0, 1, 3 randomly)
            int[] ai2Targets = { 0, 1, 3 };
            for (int step = 0; step < 45; step++)
            {
                svc.OnTurnAdvanced();
                svc.Predict(0, 1, heroes);
                localBus.Publish(new CombatActionExecutedEvent { ActorAiId = 1, TargetAiIds = new[] { 3 }, ActionType = CombatActionType.BasicAttack });

                svc.OnTurnAdvanced();
                svc.Predict(0, 2, heroes);
                int randT = ai2Targets[rng.Next(ai2Targets.Length)];
                localBus.Publish(new CombatActionExecutedEvent { ActorAiId = 2, TargetAiIds = new[] { randT }, ActionType = CombatActionType.BasicAttack });
            }

            var predFixed = svc.Predict(0, 1, heroes);
            var predRandom = svc.Predict(0, 2, heroes);

            Assert.Greater(predFixed.ModelTrust, 0.70f, $"Fixed LowestHpHunter must yield high ModelTrust, got {predFixed.ModelTrust:0.00}");
            Assert.Less(predRandom.ModelTrust, 0.20f, $"Uniform random opponent must calibrate ModelTrust near 0, got {predRandom.ModelTrust:0.00}");
        }

        // =====================================================================
        // 5 & 6. BOUNDED INFLUENCE + DIRECTIONAL REACTIONS (COMBAT, DIPLOMACY, TRADE)
        // =====================================================================

        [Test]
        public void Test05_06_BoundedInfluenceAndDirectionalReactions_CombatDiplomacyTrade()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var mem = new AIMemoryStore(db.Personalities, false);
            var dip = new DiplomacyService(db.DiplomacyConfig, mem);
            var eval = new CpuUtilityEvaluator();

            var heroes = new List<HeroUnit>(4);
            var agents = new List<AIAgent>(4);
            for (int i = 0; i < 4; i++)
            {
                var p = db.Personalities[i];
                var h = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, db.GetClassConfig(i == 0 ? HeroClassType.Paladin : (HeroClassType)(i + 1)));
                h.PrepareForRound();
                heroes.Add(h);
                agents.Add(new AIAgent(p, h, mem.GetProfile(i), eval));
            }
            // Make AI 0 (Paladin) lowest HP so LowestHpHunter (AI 1) is predicted to attack AI 0!
            heroes[0].ApplyRawHpDamage(Mathf.RoundToInt(heroes[0].MaxHp * 0.65f));

            using var svc = new OpponentModelService(_cfg, mem, localBus, () => heroes, () => dip);

            // Train AI 0's model of AI 1: strong LowestHpHunter + high Betray + high Deceive + verified accuracy
            var m = svc.GetModel(0, 1);
            for (int i = 0; i < 20; i++)
            {
                m.Observe(OpponentFeature.HitLowestHp, true, _cfg.MaxEffectiveSamples);
                m.Observe(OpponentFeature.HitMe, true, _cfg.MaxEffectiveSamples);
                m.Observe(OpponentFeature.Betray, true, _cfg.MaxEffectiveSamples);
                m.Observe(OpponentFeature.Deceive, true, _cfg.MaxEffectiveSamples);
                m.RecordPredictionEvaluation(0.85f, true, _cfg.AccuracyEmaAlpha);
            }

            // A) Combat bias check: strictly <= MaxRawUtilityBias AND boosts PaladinRaiseShield when targeted!
            var enemies = new List<HeroUnit> { heroes[1], heroes[2], heroes[3] };
            var candidates = heroes[0].Behavior.GetAvailableActions(heroes[0], enemies);
            float[] baseScores = new float[candidates.Count];
            float[] biasedScores = new float[candidates.Count];
            svc.ApplyModelBiasToScores(agents[0], candidates, biasedScores, heroes, dip);

            float shieldBias = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                float diff = biasedScores[i] - baseScores[i];
                Assert.LessOrEqual(Mathf.Abs(diff), _cfg.MaxRawUtilityBias + 0.001f,
                    $"Model bias ({diff}) must never exceed MaxModelInfluence cap ({_cfg.MaxRawUtilityBias}).");
                if (candidates[i].ActionType == CombatActionType.PaladinRaiseShield) shieldBias = diff;
            }
            Assert.Greater(shieldBias, 0.5f, "Defensive Shield bias must increase when predicted to be attacked.");

            // B) Diplomacy reaction: high pBetray lowers AcceptScore!
            float scoreNoModel = ProposalResolver.ComputeAcceptScore(agents[1], agents[0], PactType.Alliance, dip, agents, new System.Random(7), null);
            float scoreWithModel = ProposalResolver.ComputeAcceptScore(agents[1], agents[0], PactType.Alliance, dip, agents, new System.Random(7), svc);
            Assert.Less(scoreWithModel, scoreNoModel - 0.25f, "High pBetray must significantly lower Diplomacy AcceptScore.");

            // C) Trade reaction: high pDeceive lowers trade acceptance / raises penalty!
            Assert.Greater(svc.GetTradeAcceptPenalty(0, 1), 4f, "High pDeceive must create strong Trade accept penalty.");
            Assert.Greater(svc.GetTradeDetectBluffBonus(0, 1), 0.10f, "High pDeceive must raise bluff detection chance.");

            // D) LLM Prompt block includes [NHẬN ĐỊNH] compactly without extra calls
            string llmBlock = svc.BuildCompactLlmInsightsBlock(0, agents);
            Assert.IsTrue(llmBlock.Contains("[NHẬN ĐỊNH]"), "LLM prompt block must contain [NHẬN ĐỊNH].");
            Assert.Less(llmBlock.Length, 220, "LLM insights block must stay compact (<= ~25 tokens/opponent).");
        }

        // =====================================================================
        // 7. DETERMINISM BY SEED (SPEC 3.10 #7)
        // =====================================================================

        [Test]
        public void Test07_Determinism_SameSeedProducesIdenticalModelingResults()
        {
            var db = LoadDb();
            var optA = new HeadlessSimOptions { Seed = 4242, Sections = 6, EnableOpponentModeling = true, PersistMemoryAcrossSections = true, OpponentModelConfigOverride = _cfg };
            var optB = new HeadlessSimOptions { Seed = 4242, Sections = 6, EnableOpponentModeling = true, PersistMemoryAcrossSections = true, OpponentModelConfigOverride = _cfg };

            var sumA = HeadlessArenaSimulator.Run(db, optA);
            var sumB = HeadlessArenaSimulator.Run(db, optB);

            Assert.AreEqual(sumA.TotalRounds, sumB.TotalRounds);
            Assert.AreEqual(sumA.TotalTurns, sumB.TotalTurns);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(sumA.RoundWinsByAi[i], sumB.RoundWinsByAi[i], $"AI {i} round wins must be bit-identical for same seed.");
            }
        }

        // =====================================================================
        // 8. SAVE / LOAD & OLD-SAVE MIGRATION (SPEC 3.10 #8)
        // =====================================================================

        [Test]
        public void Test08_SaveLoadAndLegacyMigration_PreservesModelsAndLoadsV0Cleanly()
        {
            var db = LoadDb();
            string tempDir = Path.Combine(Path.GetTempPath(), "AIArena_Part3SaveTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveSystem.SetTestDirectoryOverride(tempDir);

                // A) Save populated model & reload
                var store1 = new AIMemoryStore(db.Personalities, loadFromDisk: false);
                var rec = store1.GetProfile(0).GetOrCreateOpponent(1);
                rec.BehaviorModel.Observe(OpponentFeature.HitLowestHp, true, 60f, 12f);
                rec.BehaviorModel.RecordPredictionEvaluation(0.75f, true, 0.2f);
                store1.Save();

                var store2 = new AIMemoryStore(db.Personalities, loadFromDisk: true);
                var loaded = store2.GetProfile(0).GetOrCreateOpponent(1).BehaviorModel;
                Assert.IsNotNull(loaded);
                Assert.AreEqual(12f, loaded.GetSamples(OpponentFeature.HitLowestHp), 0.01f);
                Assert.AreEqual(1, loaded.PredictionsEvaluated);

                // B) Write a legacy v0 save JSON WITHOUT SaveVersion or BehaviorModel -> must load cleanly without crash!
                string legacyJson = "{\"CreatedAtLocal\":\"01/01/2026\",\"LastSectionNumber\":3,\"Profiles\":[{\"AiId\":0,\"VCoin\":20,\"Opponents\":[{\"OpponentAiId\":1,\"TrustScore\":-0.4}]}]}";
                File.WriteAllText(SaveSystem.GetFullPath(AIMemoryStore.SaveFileName), legacyJson);

                var migrated = new AIMemoryStore(db.Personalities, loadFromDisk: true);
                var migModel = migrated.GetProfile(0).GetOrCreateOpponent(1).BehaviorModel;
                Assert.IsNotNull(migModel, "Migrated legacy save must initialize BehaviorModel cleanly.");
                Assert.AreEqual(0f, migModel.GetSamples(OpponentFeature.HitLowestHp), 0.001f);
                Assert.AreEqual(0.5f, migModel.GetMean(OpponentFeature.HitLowestHp), 0.001f);
            }
            finally
            {
                SaveSystem.SetTestDirectoryOverride(null);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        // =====================================================================
        // 9. 200-ROUND "AI THÔNG MINH HƠN" LEARNING CURVE VS 3 FIXED BOTS
        // =====================================================================

        [Test]
        public void Test09_SmarterAiSimulation_200RoundsVs3FixedBots_ModelImprovesWinRate()
        {
            var db = LoadDb();

            int Run200RoundsVsBots(bool enableModel, out int firstHalfWins, out int secondHalfWins, out string diag)
            {
                int fHalf = 0, sHalf = 0, roundCounter = 0;
                AIMemoryStore lastMem = null;
                var sim = HeadlessArenaSimulator.Run(db, new HeadlessSimOptions
                {
                    Seed = 9001,
                    Sections = 50,
                    MaxRoundsPerSection = 4, // exactly 200 rounds across 50 sections!
                    EnableEconomy = false,
                    EnableDiplomacy = false,
                    EnableIntents = false,
                    EnableOpponentModeling = enableModel,
                    PersistMemoryAcrossSections = true,
                    FixedEquippedRarity = ItemRarity.Rare,
                    OpponentModelConfigOverride = _cfg,
                    OnContextCreated = ctx => lastMem = ctx.Memory,
                    CombatActionOverride = (ctx, agent) =>
                    {
                        // AI 0 = Learner; AI 1 = LowestHpHunter; AI 2 = LeaderBasher; AI 3 = Grudger
                        return agent.AiId switch
                        {
                            1 => ExecuteFixedPolicyBot(FixedPolicyKind.LowestHpHunter, ctx, agent),
                            2 => ExecuteFixedPolicyBot(FixedPolicyKind.LeaderBasher, ctx, agent),
                            3 => ExecuteFixedPolicyBot(FixedPolicyKind.Grudger, ctx, agent),
                            _ => null
                        };
                    },
                    OnRoundEnd = (ctx, sec, rnd, winner, turns) =>
                    {
                        roundCounter++;
                        if (winner != null && winner.AiId == 0)
                        {
                            if (roundCounter <= 100) fHalf++;
                            else sHalf++;
                        }
                    }
                });

                firstHalfWins = fHalf;
                secondHalfWins = sHalf;
                diag = "";
                if (enableModel && lastMem != null)
                {
                    var m1 = lastMem.GetProfile(0).GetOrCreateOpponent(1).BehaviorModel;
                    var m2 = lastMem.GetProfile(0).GetOrCreateOpponent(2).BehaviorModel;
                    var m3 = lastMem.GetProfile(0).GetOrCreateOpponent(3).BehaviorModel;
                    diag = $" | Learned[Bot1 LowHP={m1.GetMean(OpponentFeature.HitLowestHp):0.00} acc={m1.AccuracyPercentEma:0.00} trust={m1.ComputeModelTrust(_cfg.MinPredictionsForTrust, _cfg.TrustSaturationSkill):0.00}; " +
                           $"Bot2 Lead={m2.GetMean(OpponentFeature.HitLeader):0.00} acc={m2.AccuracyPercentEma:0.00} trust={m2.ComputeModelTrust(_cfg.MinPredictionsForTrust, _cfg.TrustSaturationSkill):0.00}; " +
                           $"Bot3 Rev={m3.GetMean(OpponentFeature.Revenge):0.00} acc={m3.AccuracyPercentEma:0.00} trust={m3.ComputeModelTrust(_cfg.MinPredictionsForTrust, _cfg.TrustSaturationSkill):0.00}]";
                }
                return sim.RoundWinsByAi[0];
            }

            int winsOff = Run200RoundsVsBots(false, out int offH1, out int offH2, out _);
            int winsOn = Run200RoundsVsBots(true, out int onH1, out int onH2, out string diag);
            float rateOff = winsOff / 200f * 100f;
            float rateOn = winsOn / 200f * 100f;
            float gainPts = rateOn - rateOff;

            Debug.Log($"[Part 3 — 200-Round 'AI Smarter' vs 3 Fixed Bots] " +
                      $"Model OFF: {winsOff}/200 ({rateOff:0.0}%, H1={offH1}, H2={offH2}) | " +
                      $"Model ON: {winsOn}/200 ({rateOn:0.0}%, H1={onH1}, H2={onH2}) | Gain: {gainPts:+0.0;-0.0} pts{diag}");

            Assert.Greater(winsOn, winsOff, $"AI with Opponent Modeling ON ({rateOn:0.0}%) must outperform OFF ({rateOff:0.0}%).");
            Assert.GreaterOrEqual(onH2, onH1 - 3, "Second-half win rate must remain at or above early learning phase.");
        }

        // =====================================================================
        // 10. 4-AI BALANCE PARITY & NO OSCILLATION / INFINITE LOOPS
        // =====================================================================

        [Test]
        public void Test10_AllFourAisModeling_PreservesClassBalanceAndZeroStallLoops()
        {
            var db = LoadDb();
            var sum = HeadlessArenaSimulator.Run(db, new HeadlessSimOptions
            {
                Seed = 7777,
                Sections = 50,
                EnableEconomy = true,
                EnableTrades = true,
                EnableDiplomacy = true,
                EnableIntents = true,
                EnableOpponentModeling = true,
                PersistMemoryAcrossSections = true,
                OpponentModelConfigOverride = _cfg
            });

            Debug.Log($"[Part 3 — 4-AI Balance ({sum.TotalRounds} rounds)] " +
                      $"War={sum.RoundWinsByClass[1] * 100f / sum.TotalRounds:0.0}%, " +
                      $"Mage={sum.RoundWinsByClass[2] * 100f / sum.TotalRounds:0.0}%, " +
                      $"Arc={sum.RoundWinsByClass[3] * 100f / sum.TotalRounds:0.0}%, " +
                      $"Pal={sum.RoundWinsByClass[4] * 100f / sum.TotalRounds:0.0}% | TurnLimitHits={sum.MaxTurnLimitHits}");

            Assert.AreEqual(0, sum.MaxTurnLimitHits, "No round may stall past MaxTurnsPerRound when all 4 AIs model each other.");
            for (int c = 1; c <= 4; c++)
            {
                float rate = sum.RoundWinsByClass[c] / (float)sum.TotalRounds;
                Assert.GreaterOrEqual(rate, 0.16f, $"{(HeroClassType)c} win rate dropped too low ({rate:P1}).");
                Assert.LessOrEqual(rate, 0.35f, $"{(HeroClassType)c} win rate rose too high ({rate:P1}).");
            }
        }

        // =====================================================================
        // 11. PERFORMANCE CHECK (< 1ms PER PREDICTION + APPLY CYCLE)
        // =====================================================================

        [Test]
        public void Test11_Performance_PredictAndApplyModelBias_SubMillisecond()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var mem = new AIMemoryStore(db.Personalities, false);
            var eval = new CpuUtilityEvaluator();
            var heroes = new List<HeroUnit>(4);
            var agents = new List<AIAgent>(4);
            for (int i = 0; i < 4; i++)
            {
                var p = db.Personalities[i];
                var h = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, db.GetClassConfig((HeroClassType)(i + 1)));
                h.PrepareForRound();
                heroes.Add(h);
                agents.Add(new AIAgent(p, h, mem.GetProfile(i), eval));
            }

            using var svc = new OpponentModelService(_cfg, mem, localBus, () => heroes);
            var enemies = new List<HeroUnit> { heroes[1], heroes[2], heroes[3] };
            var candidates = heroes[0].Behavior.GetAvailableActions(heroes[0], enemies);
            float[] scores = new float[candidates.Count];

            // Warmup
            svc.ApplyModelBiasToScores(agents[0], candidates, scores, heroes);

            var sw = Stopwatch.StartNew();
            const int iterations = 1000;
            for (int i = 0; i < iterations; i++)
            {
                svc.OnTurnAdvanced();
                svc.ApplyModelBiasToScores(agents[0], candidates, scores, heroes);
            }
            sw.Stop();

            double msPerCall = sw.Elapsed.TotalMilliseconds / iterations;
            Debug.Log($"[Part 3 Perf] Predict+ApplyModelBias = {msPerCall:0.0000} ms/turn (1000 turns in {sw.Elapsed.TotalMilliseconds:0.1} ms)");
            Assert.Less(msPerCall, 0.5, "Predict + ApplyModelBias must execute well below 1ms per turn.");
        }
    }
}
