using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Drama;
using AIArena.Economy;
using NUnit.Framework;
using UnityEngine;

namespace AIArena.Tests
{
    /// <summary>
    /// Complete SPEC Part 5 verification suite (all 10 required test cases):
    /// 14 HighlightTypes detection + negative controls, Novelty decay + Top-3/Top-50,
    /// Commentary templates + anti-repeat + pacing/interrupt, Zero Private Info Leak trap,
    /// LLM rewrite validator & error fallback, RivalryTracker persistence, DramaMetrics headless accuracy,
    /// 200-round Baseline Drama Report, and EXACT Part-5 ON/OFF gameplay determinism proof.
    /// </summary>
    public sealed class HighlightAndDramaTests
    {
        private HighlightAndCommentaryConfigSO _cfg;

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<HighlightAndCommentaryConfigSO>();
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

        private static List<HeroUnit> Make4Heroes(GameDatabaseConfig db)
        {
            var list = new List<HeroUnit>(4);
            for (int i = 0; i < 4; i++)
            {
                var h = new HeroUnit(i, db.Personalities[i].DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, db.GetClassConfig((HeroClassType)(i + 1)));
                h.PrepareForRound();
                list.Add(h);
            }
            return list;
        }

        private sealed class FakeLlmCompleter : IRawLlmCompleter
        {
            private readonly string _response;
            private readonly bool _throwErr;
            public bool IsLlmAvailable => true;
            public FakeLlmCompleter(string response, bool throwErr = false) { _response = response; _throwErr = throwErr; }
            public Task<string> CompleteRawPromptAsync(string prompt, float timeoutSeconds, float temperature, int maxTokens, CancellationToken ct)
            {
                if (_throwErr) throw new TimeoutException("Simulated LLM timeout");
                return Task.FromResult(_response);
            }
        }

        // =====================================================================
        // 1. ALL 14 HIGHLIGHT TYPES DETECTED + NEGATIVE CONTROL
        // =====================================================================

        [Test]
        public void Test01_All14HighlightTypes_DetectedAccurately_AndNegativeControlsSilent()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var mem = new AIMemoryStore(db.Personalities, false);
            var dip = new DiplomacyService(db.DiplomacyConfig, mem);
            var heroes = Make4Heroes(db);
            var seen = new HashSet<HighlightType>();

            using var svc = new HighlightAndDramaService(_cfg, localBus, mem, null, () => heroes, () => dip, () => 1, () => 1);
            svc.OnHighlightDetected += h => seen.Add(h.Type);

            // Make AI 1 weakest strength -> Upset when AI 1 wins!
            heroes[0].Inventory.Equip(db.Weapons.Find(w => w.RequiredClass == HeroClassType.Warrior && w.Rarity == ItemRarity.Legendary), HeroClassType.Warrior);
            heroes[2].Inventory.Equip(db.Weapons.Find(w => w.RequiredClass == HeroClassType.Archer && w.Rarity == ItemRarity.Legendary), HeroClassType.Archer);
            heroes[3].Inventory.Equip(db.Weapons.Find(w => w.RequiredClass == HeroClassType.Paladin && w.Rarity == ItemRarity.Legendary), HeroClassType.Paladin);
            foreach (var h in heroes) h.PrepareForRound();

            svc.OnRoundStarted(heroes);
            svc.OnTurnStarted(1, heroes);

            // Negative control: un-revealed trade deception & common drop must NOT trigger ScamRevealed or LegendaryDrop!
            localBus.Publish(new TradeResolvedEvent { InitiatorAiId = 0, TargetAiId = 1, Accepted = false, WasDeception = true, DeceptionRevealed = false });
            localBus.Publish(new WeaponDroppedEvent { AiId = 0, Rarity = ItemRarity.Common, WeaponName = "Kiếm Gỗ" });
            Assert.IsFalse(seen.Contains(HighlightType.ScamRevealed), "Hidden scam must NOT fire ScamRevealed.");
            Assert.IsFalse(seen.Contains(HighlightType.LegendaryDrop), "Common drop must NOT fire LegendaryDrop.");

            // Trigger LegendaryDrop & ScamRevealed (revealed)
            localBus.Publish(new WeaponDroppedEvent { AiId = 1, Rarity = ItemRarity.Legendary, WeaponName = "Thần Trượng" });
            localBus.Publish(new TradeResolvedEvent { InitiatorAiId = 2, TargetAiId = 1, Accepted = true, WasDeception = true, DeceptionRevealed = true });

            // Trigger FirstBlood + BigHit (>= 35% MaxHp)
            int bigDmg = Mathf.CeilToInt(heroes[2].MaxHp * 0.40f);
            heroes[2].ApplyRawHpDamage(bigDmg);
            localBus.Publish(new DamageDealtEvent { AttackerAiId = 0, TargetAiId = 2, Amount = bigDmg });

            // Trigger ClutchDefense (>= 40% MaxHp healed in one turn)
            int clutchHeal = Mathf.CeilToInt(heroes[1].MaxHp * 0.45f);
            localBus.Publish(new HealAppliedEvent { HealerAiId = 1, TargetAiId = 1, Amount = clutchHeal });

            // Trigger Betrayal + WantedDown
            localBus.Publish(new DiplomacyBetrayalEvent { BetrayerAiId = 0, BetrayerName = "Bíp", VictimAiId = 1, VictimName = "Cọc", BrokenPactType = PactType.Alliance });
            localBus.Publish(new WantedStatusChangedEvent { AiId = 0, DisplayName = "Bíp", IsWanted = false, ClaimedByAiId = 1, ClaimedByName = "Cọc", BountyCoin = 8 });

            // Trigger KillSteal (AI 0 chips AI 2 to 6% HP, then AI 3 finishes AI 2!)
            heroes[2].ApplyRawHpDamage(heroes[2].CurrentHp - Mathf.Max(1, Mathf.RoundToInt(heroes[2].MaxHp * 0.06f)));
            svc.OnTurnStarted(2, heroes);
            localBus.Publish(new DamageDealtEvent { AttackerAiId = 0, TargetAiId = 2, Amount = 1 });
            heroes[2].ApplyRawHpDamage(9999);
            localBus.Publish(new DamageDealtEvent { AttackerAiId = 3, TargetAiId = 2, Amount = 12 });

            // Trigger AllianceEndsInBlood + Revenge (AI 1 kills AI 0 who betrayed AI 1, while active alliance exists!)
            dip.CreatePact(1, "Cọc", 0, "Bíp", PactType.Alliance, 2, false);
            heroes[0].ApplyRawHpDamage(9999);
            localBus.Publish(new DamageDealtEvent { AttackerAiId = 1, TargetAiId = 0, Amount = 30 });

            // Trigger FinalDuel (only AI 1 & AI 3 alive, both <= 40% HP) + Comeback (AI 1 dipped <= 15% HP)
            heroes[1].ApplyRawHpDamage(Mathf.RoundToInt(heroes[1].MaxHp * 0.88f));
            heroes[3].ApplyRawHpDamage(Mathf.RoundToInt(heroes[3].MaxHp * 0.70f));
            svc.OnTurnStarted(3, heroes);

            // End 3 rounds won by AI 1 to trigger Comeback, Upset, AND Streak!
            svc.OnRoundEnded(1, 3, heroes);
            svc.OnRoundStarted(heroes); svc.OnRoundEnded(1, 2, heroes);
            svc.OnRoundStarted(heroes); svc.OnRoundEnded(1, 2, heroes);

            foreach (HighlightType t in Enum.GetValues(typeof(HighlightType)))
            {
                Assert.IsTrue(seen.Contains(t), $"HighlightType.{t} was not detected!");
            }
        }

        // =====================================================================
        // 2. NOVELTY DECAY + TOP-3 / TOP-50 SELECTION
        // =====================================================================

        [Test]
        public void Test02_NoveltyDecay_ReducesRepeatedScore_AndTop3Top50Sorted()
        {
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            using var svc = new HighlightAndDramaService(_cfg, localBus);

            // Repeat BigHit across 3 consecutive rounds -> noveltyFactor must penalize round 3!
            svc.OnRoundStarted();
            float s1 = svc.EmitHighlight(HighlightType.BigHit, 0, "Bíp", 1, "Cọc", "", 50).FinalScore;
            svc.OnRoundEnded(0, 3);

            svc.OnRoundStarted();
            svc.EmitHighlight(HighlightType.BigHit, 0, "Bíp", 1, "Cọc", "", 50);
            svc.OnRoundEnded(0, 3);

            svc.OnRoundStarted();
            float s3 = svc.EmitHighlight(HighlightType.BigHit, 0, "Bíp", 1, "Cọc", "", 50).FinalScore;
            // Also emit 4 more highlights in round 3 to verify Top-3 descending sort
            svc.EmitHighlight(HighlightType.Betrayal, 1, "Cọc", 2, "Mưu", "", 0);
            svc.EmitHighlight(HighlightType.Revenge, 2, "Mưu", 1, "Cọc", "", 30);
            svc.EmitHighlight(HighlightType.FirstBlood, 0, "Bíp", 1, "Cọc", "", 10);
            svc.EmitHighlight(HighlightType.LegendaryDrop, 3, "Keo", -1, "Thần Kiếm", "", 0);
            svc.OnRoundEnded(0, 4);

            Assert.Less(s3, s1, "Novelty penalty must decrease repeated highlight scores inside NoveltyWindow.");
            Assert.AreEqual(3, svc.LastRoundTop3.Count);
            Assert.GreaterOrEqual(svc.LastRoundTop3[0].FinalScore, svc.LastRoundTop3[1].FinalScore);
            Assert.GreaterOrEqual(svc.LastRoundTop3[1].FinalScore, svc.LastRoundTop3[2].FinalScore);
            Assert.AreEqual(HighlightType.Betrayal, svc.LastRoundTop3[0].Type);
        }

        // =====================================================================
        // 3 & 4. COMMENTARY TEMPLATES, ANTI-REPEAT, PACING/INTERRUPT, ZERO LEAK
        // =====================================================================

        [Test]
        public void Test03_04_Commentary_AntiRepeat_PacingInterrupt_AndZeroPrivateLeak()
        {
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            using var drama = new HighlightAndDramaService(_cfg, localBus);
            using var comm = new CommentaryService(_cfg, drama, localBus);

            var emitted = new List<CommentaryBroadcastEvent>();
            localBus.Subscribe<CommentaryBroadcastEvent>(e => emitted.Add(e));

            // 1. Emit BigHit (35) -> goes live immediately; emit FirstBlood (15) 0.2s later -> queued by minGap!
            drama.OnRoundStarted();
            drama.EmitHighlight(HighlightType.BigHit, 0, "Bíp", 1, "Cọc", "", 48);
            comm.Tick(0.2f);
            drama.EmitHighlight(HighlightType.FirstBlood, 2, "Mưu", 3, "Keo", "", 14);
            Assert.AreEqual(1, emitted.Count, "Low-score commentary must wait for CommentaryMinGap.");

            // 2. Emit Betrayal (85 >= 80) -> MUST interrupt immediately!
            drama.EmitHighlight(HighlightType.Betrayal, 1, "Cọc", 0, "Bíp", "", 0, repeatCount: 2);
            Assert.AreEqual(2, emitted.Count, "High-score (>=80) highlight must interrupt minGap immediately.");
            Assert.IsTrue(emitted[1].IsInterrupt);

            // 3. Anti-repeat check across 3 consecutive renders of same HighlightType
            string l1 = comm.RenderOfflineTemplate(new HighlightEvent { Type = HighlightType.Revenge, ActorName = "Bíp", TargetName = "Cọc" });
            string l2 = comm.RenderOfflineTemplate(new HighlightEvent { Type = HighlightType.Revenge, ActorName = "Bíp", TargetName = "Cọc" });
            string l3 = comm.RenderOfflineTemplate(new HighlightEvent { Type = HighlightType.Revenge, ActorName = "Bíp", TargetName = "Cọc" });
            Assert.AreNotEqual(l1, l2, "Anti-repeat must not reuse same template consecutively.");
            Assert.AreNotEqual(l2, l3, "Anti-repeat must vary templates.");

            // 4. Privacy trap: hidden un-revealed scam with trap secret name MUST never appear in commentary!
            localBus.Publish(new TradeResolvedEvent
            {
                InitiatorAiId = 0, TargetAiId = 1, OfferedItemName = "SECRET_TRAP_TOKEN_XYZ",
                Accepted = false, WasDeception = true, DeceptionRevealed = false
            });
            for (int i = 0; i < emitted.Count; i++)
            {
                Assert.IsFalse(emitted[i].Text.Contains("SECRET_TRAP_TOKEN_XYZ"), "Commentary must NEVER leak hidden trade info!");
            }
        }

        // =====================================================================
        // 5. LLM REWRITE VALIDATOR & FALLBACK SAFETY
        // =====================================================================

        [Test]
        public void Test05_LlmCommentaryRewrite_RejectsBadJsonThoughtFakeNameOrTimeout_AndFallsBack()
        {
            _cfg.EnableLlmEndOfRoundRewrite = true;
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            using var drama = new HighlightAndDramaService(_cfg, localBus);
            using var comm = new CommentaryService(_cfg, drama, localBus);
            var validNames = new[] { "Bíp", "Cọc", "Mưu", "Keo" };

            Assert.IsFalse(comm.ValidateCommentaryLine("{\"thought\": true, \"text\": \"Bíp đánh Cọc\"}", validNames, out _));
            Assert.IsFalse(comm.ValidateCommentaryLine("Nhân vật Xạ Thủ Lạ Mặt vừa thắng lớn!", validNames, out _));
            Assert.IsFalse(comm.ValidateCommentaryLine("Bíp " + new string('a', 140), validNames, out _));
            Assert.IsTrue(comm.ValidateCommentaryLine("Cú phản bội chấn động từ Cọc vào thẳng lưng Bíp!", validNames, out string ok));
            Assert.IsNotEmpty(ok);

            var list = new List<HighlightEvent>
            {
                new() { Type = HighlightType.Betrayal, ActorName = "Cọc", TargetName = "Bíp", CommentaryText = "TEMPLATE_FALLBACK" }
            };

            // Malformed JSON -> preserves template without throwing
            comm.RewriteTopHighlightsWithLlmAsync(list, validNames, new FakeLlmCompleter("not json at all")).GetAwaiter().GetResult();
            Assert.AreEqual("TEMPLATE_FALLBACK", list[0].CommentaryText);

            // Timeout exception -> preserves template without throwing
            comm.RewriteTopHighlightsWithLlmAsync(list, validNames, new FakeLlmCompleter(null, throwErr: true)).GetAwaiter().GetResult();
            Assert.AreEqual("TEMPLATE_FALLBACK", list[0].CommentaryText);

            // Valid JSON -> cleanly rewrites
            comm.RewriteTopHighlightsWithLlmAsync(list, validNames, new FakeLlmCompleter("{\"lines\":[\"Cọc trở mặt đâm Bíp khiến cả sân nổ tung!\"]}")).GetAwaiter().GetResult();
            Assert.AreEqual("Cọc trở mặt đâm Bíp khiến cả sân nổ tung!", list[0].CommentaryText);
        }

        // =====================================================================
        // 6. RIVALRY TRACKER COUNTS, TIERS & PERSISTENCE
        // =====================================================================

        [Test]
        public void Test06_RivalryTracker_CountsTiersAndPersistsAcrossReload()
        {
            var db = LoadDb();
            string tempDir = Path.Combine(Path.GetTempPath(), "AIArena_Part5Rivalry_" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveSystem.SetTestDirectoryOverride(tempDir);
                using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
                var mem1 = new AIMemoryStore(db.Personalities, false);
                using var svc = new HighlightAndDramaService(_cfg, localBus, mem1);

                // 3 betrayals (3*3 = 9 >= RivalryTier3Score) -> Tier 3 "Tử thù"!
                for (int i = 0; i < 3; i++)
                {
                    localBus.Publish(new DiplomacyBetrayalEvent { BetrayerAiId = 1, BetrayerName = "Cọc", VictimAiId = 0, VictimName = "Bíp" });
                }
                Assert.AreEqual(3, svc.GetRivalryTier(0, 1), "3 betrayals must reach Rivalry Tier 3.");
                mem1.Save();

                var mem2 = new AIMemoryStore(db.Personalities, true);
                var reloaded = mem2.GetOrCreateRivalryPair(0, 1);
                Assert.AreEqual(3, reloaded.Betrayals);
                Assert.AreEqual(3, reloaded.GetTier(_cfg));
            }
            finally
            {
                SaveSystem.SetTestDirectoryOverride(null);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        // =====================================================================
        // 7. DRAMAMETRICS: ONE-SIDED BORING VS COMEBACK+BETRAYAL DRAMATIC
        // =====================================================================

        [Test]
        public void Test07_DramaMetrics_DistinguishesBoringOneSidedVsDramaticComebackBetrayal()
        {
            var db = LoadDb();
            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);
            var heroes = Make4Heroes(db);
            using var svc = new HighlightAndDramaService(_cfg, localBus, null, null, () => heroes);

            // Scenario A: One-sided boring stomp (AI 0 stays at 100% HP all 6 turns, 0 lead changes, 0 betrayals, 2 stall turns)
            svc.OnRoundStarted(heroes);
            heroes[1].ApplyRawHpDamage(30); heroes[2].ApplyRawHpDamage(40); heroes[3].ApplyRawHpDamage(40);
            for (int t = 1; t <= 6; t++) svc.OnTurnStarted(t, heroes);
            var boring = svc.OnRoundEnded(0, 6, heroes);

            // Scenario B: Dramatic thriller (lead changes + betrayal + comeback from 10% HP + FinalDuel!)
            foreach (var h in heroes) h.PrepareForRound();
            svc.OnRoundStarted(heroes);
            svc.OnTurnStarted(1, heroes);
            localBus.Publish(new DiplomacyPactChangedEvent { AiA = 0, AiB = 1, Type = PactType.Alliance, Status = PactStatus.Active });
            localBus.Publish(new DamageDealtEvent { AttackerAiId = 1, TargetAiId = 0, Amount = 40 });
            heroes[0].ApplyRawHpDamage(Mathf.RoundToInt(heroes[0].MaxHp * 0.90f)); // AI 0 dips to 10%!
            svc.OnTurnStarted(2, heroes);
            localBus.Publish(new DiplomacyBetrayalEvent { BetrayerAiId = 1, BetrayerName = "Cọc", VictimAiId = 0, VictimName = "Bíp" });
            heroes[1].ApplyRawHpDamage(Mathf.RoundToInt(heroes[1].MaxHp * 0.72f));
            heroes[2].ApplyRawHpDamage(9999); heroes[3].ApplyRawHpDamage(9999);
            svc.OnTurnStarted(3, heroes);
            localBus.Publish(new DamageDealtEvent { AttackerAiId = 0, TargetAiId = 1, Amount = 60 });
            var dramatic = svc.OnRoundEnded(0, 3, heroes);

            Assert.Greater(boring.DominanceIndex, 0.75f, "One-sided stomp must have high DominanceIndex.");
            Assert.Greater(dramatic.DramaScore, boring.DramaScore + 25f,
                $"Dramatic round ({dramatic.DramaScore:0.0}) must score far higher than boring stomp ({boring.DramaScore:0.0}).");
            Assert.IsTrue(dramatic.ComebackFlag);
            Assert.Greater(dramatic.BetrayalCount, 0);
        }

        // =====================================================================
        // 8. 200-ROUND HEADLESS BASELINE DRAMA REPORT (FOR PARTS 4 & 6)
        // =====================================================================

        [Test]
        public void Test08_Baseline200Rounds_ComputesAndReportsDramaStats()
        {
            var db = LoadDb();
            var sum = HeadlessArenaSimulator.Run(db, new HeadlessSimOptions
            {
                Seed = 5050,
                Sections = 36, // ~200-240 real rounds with economy, trades, diplomacy, intents, modeling
                EnableEconomy = true,
                EnableTrades = true,
                EnableDiplomacy = true,
                EnableIntents = true,
                EnableOpponentModeling = true,
                EnableDramaMetrics = true,
                PersistMemoryAcrossSections = true,
                HighlightConfigOverride = _cfg
            });

            var ds = sum.DramaStats;
            Debug.Log($"[Part 5 — Baseline Drama Report ({ds.Rounds} rounds)] " +
                      $"MeanDrama={ds.MeanDramaScore:0.0}/100, P10={ds.P10DramaScore:0.0}, " +
                      $"BoringHiepRate={ds.BoringHiepRate * 100f:0.0}%, " +
                      $"AvgHighlights={ds.AvgHighlightsPerRound:0.00}/round, " +
                      $"AllianceRate={ds.AllianceRoundRate * 100f:0.0}%, " +
                      $"BetrayPerAlliance={ds.BetrayalPerAllianceRate * 100f:0.0}%, " +
                      $"MeanDom={ds.MeanDominanceIndex:0.00}");

            Assert.GreaterOrEqual(ds.Rounds, 180, "Baseline should cover ~200+ rounds.");
            Assert.Greater(ds.MeanDramaScore, 15f);
            Assert.GreaterOrEqual(ds.AvgHighlightsPerRound, 0.8f);
            Assert.LessOrEqual(ds.AvgHighlightsPerRound, 8.0f);
        }

        // =====================================================================
        // 9. ZERO GAMEPLAY IMPACT: PART 5 ON VS OFF BIT-IDENTICAL MATCH OUTCOMES
        // =====================================================================

        [Test]
        public void Test09_ZeroGameplayImpact_Part5OnVsOff_BitIdenticalOutcomes()
        {
            var db = LoadDb();
            var sumOff = HeadlessArenaSimulator.Run(db, new HeadlessSimOptions
            {
                Seed = 8888, Sections = 12,
                EnableEconomy = true, EnableTrades = true, EnableDiplomacy = true,
                EnableIntents = true, EnableOpponentModeling = true,
                EnableDramaMetrics = false, HighlightConfigOverride = _cfg
            });

            var sumOn = HeadlessArenaSimulator.Run(db, new HeadlessSimOptions
            {
                Seed = 8888, Sections = 12,
                EnableEconomy = true, EnableTrades = true, EnableDiplomacy = true,
                EnableIntents = true, EnableOpponentModeling = true,
                EnableDramaMetrics = true, HighlightConfigOverride = _cfg
            });

            Assert.AreEqual(sumOff.TotalRounds, sumOn.TotalRounds, "Part 5 ON/OFF must run exact same round count.");
            Assert.AreEqual(sumOff.TotalTurns, sumOn.TotalTurns, "Part 5 ON/OFF must run exact same turn count.");
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(sumOff.RoundWinsByAi[i], sumOn.RoundWinsByAi[i], $"AI {i} wins must be bit-identical.");
                Assert.AreEqual(sumOff.SectionWinsByAi[i], sumOn.SectionWinsByAi[i], $"AI {i} section wins must be bit-identical.");
            }
            Assert.Greater(sumOn.DramaStats.Rounds, 0);
        }
    }
}
