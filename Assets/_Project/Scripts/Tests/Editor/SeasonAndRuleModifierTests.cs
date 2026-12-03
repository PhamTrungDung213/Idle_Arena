using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.AI.OpponentModel;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Drama;
using AIArena.Economy;
using AIArena.Seasons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AIArena.Tests
{
    /// <summary>
    /// Comprehensive SPEC Part 4 verification suite (all 9 criteria in SPEC 4.9):
    /// modifier lifecycle/expiry/blocksEvents, O(1) 0-alloc RuleModifierService + legacy read-through,
    /// AI utility & disabled skill awareness, SeasonDirector counter-meta & constraints,
    /// transition forgetting hooks, mid-season save/restore + legacy migration,
    /// 100-round per-modifier simulation across all 12 rules, 6-season rotation balance & drama report,
    /// and knowledge obsolescence + recovery after rule switch.
    /// </summary>
    public sealed class SeasonAndRuleModifierTests
    {
        private GameDatabaseConfig _db;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            Assert.IsNotNull(_db, "GameDatabaseConfig must exist.");
            Assert.IsNotNull(_db.SeasonConfig, "SeasonConfig must be wired in GameDatabaseConfig.");
            Assert.GreaterOrEqual(_db.SeasonConfig.SeasonModifiers.Count, 12, "Must have at least 12 Season Modifiers.");
            Assert.GreaterOrEqual(_db.SeasonConfig.RoundEvents.Count, 4, "Must have at least 4 Round Events.");
        }

        private SeasonConfigSO CloneSeasonConfig(bool enabled = true, int sectionsPerSeason = 4, float eventChance = 0.35f)
        {
            var cfg = UnityEngine.Object.Instantiate(_db.SeasonConfig);
            cfg.EnableSeasons = enabled;
            cfg.SectionsPerSeason = sectionsPerSeason;
            cfg.RoundEventChance = eventChance;
            return cfg;
        }

        private static RuleModifierSO MakeTempMod(string id, RuleModifierCategory cat, RuleModifierTags tags, float[] deltas, string[] excl, bool blocksEvents, params RuleEffect[] effects)
        {
            var m = ScriptableObject.CreateInstance<RuleModifierSO>();
            m.Id = id;
            m.DisplayName = id;
            m.Description = id;
            m.Category = cat;
            m.Tags = tags;
            m.ClassPowerDelta = deltas ?? new float[4];
            m.ExclusiveWith = excl ?? Array.Empty<string>();
            m.BlocksEvents = blocksEvents;
            m.Enabled = true;
            m.Effects = effects ?? Array.Empty<RuleEffect>();
            return m;
        }

        [Test]
        public void Test01_ModifierLifecycle_RoundEventSingleSection_AndBlocksEvents()
        {
            using var scope = EventBus.BeginIsolatedScope(out var bus);
            var cfg = CloneSeasonConfig(enabled: true, sectionsPerSeason: 2, eventChance: 1.0f); // 100% event chance
            var rules = new RuleModifierService(cfg);
            var mem = new AIMemoryStore(_db.Personalities, loadFromDisk: false);
            var dir = new SeasonDirector(cfg, rules, mem, null, bus);
            dir.InitializeOriginSeason(1, emitEvent: false, seed: 42);

            // Origin season has 0 modifiers, does not block events -> RollRoundEvent triggers 1 event
            var evt = dir.RollRoundEventForNewSection();
            Assert.IsNotNull(evt, "Round event should trigger when RoundEventChance=1.0 and blocksEvents=false.");
            Assert.AreEqual(evt.Id, dir.State.ActiveRoundEventId);
            Assert.AreEqual(1, rules.ActiveModifiers.Count);

            // End Section 1 -> Round Event expires strictly after 1 Section!
            bool seasonEnded = dir.OnSectionCompleted(0, null, default);
            Assert.IsFalse(seasonEnded, "Season should not end after Section 1 of 2.");
            Assert.IsEmpty(dir.State.ActiveRoundEventId, "Round Event must expire after its single Section.");
            Assert.AreEqual(0, rules.ActiveModifiers.Count, "Round Event must be removed from RuleModifierService.");

            // Test blocksEvents: activate season_false_peace (BlocksEvents == true) -> Round Event MUST NOT trigger!
            var falsePeace = cfg.FindModifierById("season_false_peace");
            Assert.IsNotNull(falsePeace);
            Assert.IsTrue(falsePeace.BlocksEvents);
            dir.State.ActiveModifierIds.Clear();
            dir.State.ActiveModifierIds.Add(falsePeace.Id);
            rules.SetActiveModifiers(new[] { falsePeace });
            var blockedEvt = dir.RollRoundEventForNewSection();
            Assert.IsNull(blockedEvt, "Season modifier with BlocksEvents=true MUST block Round Events.");
            Assert.IsEmpty(dir.State.ActiveRoundEventId);

            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void Test02_RuleModifierService_CombineClampZeroAlloc_AndLegacyReadThrough()
        {
            using var scope = EventBus.BeginIsolatedScope(out _);
            var cfg = CloneSeasonConfig(enabled: true);
            var rules = new RuleModifierService(cfg);

            // 1. Combine & Clamp [0.5, 2.0]
            var modA = MakeTempMod("a", RuleModifierCategory.Combat, RuleModifierTags.None, null, null, false,
                new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, Value = 1.8f },
                new RuleEffect { EffectType = RuleEffectType.HealingMult, Value = 0.5f },
                new RuleEffect { EffectType = RuleEffectType.ShopPriceMult, Value = 1.5f },
                new RuleEffect { EffectType = RuleEffectType.DiplomacyParam, DiplomacyTarget = DiplomacyParamTarget.BackstabBonus, Value = 1.5f });
            var modB = MakeTempMod("b", RuleModifierCategory.Combat, RuleModifierTags.None, null, null, false,
                new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, Value = 1.8f }, // 1.8*1.8=3.24 -> clamped to 2.0
                new RuleEffect { EffectType = RuleEffectType.HealingMult, Value = 0.4f });     // 0.5*0.4=0.20 -> clamped to 0.5

            rules.SetActiveModifiers(new[] { modA, modB });
            Assert.AreEqual(2.0f, rules.GetDamageDealtMult(HeroClassType.Warrior), 0.001f, "Combined mult must clamp at MultCapMax=2.0.");
            Assert.AreEqual(0.5f, rules.GetHealingMult(2), 0.001f, "Combined mult must clamp at MultCapMin=0.5.");

            // 2. Zero heap allocation on query loop
            long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
            float sink = 0f;
            for (int i = 0; i < 1000; i++)
            {
                sink += rules.GetDamageDealtMult(HeroClassType.Archer, DamageSourceFilter.Ranged);
                sink += rules.GetHealingMult(2);
                sink += rules.GetShopPriceMult();
                sink += rules.GetBackstabBonus(0.20f);
                if (rules.IsSkillDisabled(CombatActionType.ArcherSnipeShot)) sink += 1f;
            }
            long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
            Assert.Greater(sink, 0f);
            Assert.AreEqual(0L, afterAlloc - beforeAlloc, "RuleModifierService queries must allocate 0 bytes!");

            // 3. Legacy systems read through RuleModifierService!
            var mem = new AIMemoryStore(_db.Personalities, loadFromDisk: false);
            var dip = new DiplomacyService(_db.DiplomacyConfig, mem);
            dip.AttachRuleModifiers(rules);
            Assert.AreEqual(_db.DiplomacyConfig.BackstabBonusPercent * 1.5f, dip.EffectiveBackstabBonusPercent, 0.001f,
                "DiplomacyService must read BackstabBonus through RuleModifierService.");

            var dropSvc = new WeaponDropService(_db.Weapons, _db.Economy);
            var shopSvc = new ShopService(_db.Economy, dropSvc, _db.Consumables);
            shopSvc.AttachRuleModifiers(rules);
            var commonSword = _db.Weapons.Find(w => w.Rarity == ItemRarity.Common);
            int basePrice = _db.Economy.GetBasePriceForRarity(ItemRarity.Common);
            Assert.AreEqual(Mathf.RoundToInt(basePrice * 1.5f), shopSvc.GetWeaponPrice(commonSword),
                "ShopService must read ShopPriceMult through RuleModifierService.");

            var resolver = new CombatResolver(_db.Rules);
            resolver.AttachRuleModifiers(rules);
            var hA = new HeroUnit(0, "Bíp", new CurrencyWallet(0), new HeroInventory(0, 4));
            var hB = new HeroUnit(1, "Cọc", new CurrencyWallet(1), new HeroInventory(1, 4));
            HeroFactory.ConfigureHeroClass(hA, _db.GetClassConfig(HeroClassType.Warrior));
            HeroFactory.ConfigureHeroClass(hB, _db.GetClassConfig(HeroClassType.Paladin));
            hA.AttachRuleModifiers(rules);
            hB.AttachRuleModifiers(rules);
            int dmgMod = resolver.DealDamage(hA, hB, 20f, new System.Random(1), canCrit: false);
            rules.ClearAllModifiers();
            int dmgBase = resolver.DealDamage(hA, hB, 20f, new System.Random(1), canCrit: false);
            Assert.Greater(dmgMod, dmgBase * 1.7f, "CombatResolver must apply DamageDealtMult from RuleModifierService.");

            // 4. Master toggle OFF = exact identity (0 modifiers)
            cfg.EnableSeasons = false;
            rules.SetActiveModifiers(new[] { modA });
            Assert.IsFalse(rules.HasActiveModifiers);
            Assert.AreEqual(1.0f, rules.GetDamageDealtMult(HeroClassType.Warrior), 0.001f);

            UnityEngine.Object.DestroyImmediate(modA);
            UnityEngine.Object.DestroyImmediate(modB);
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void Test03_DisabledSkillNeverChosen_AndUtilityAndIntentReflectModifiers()
        {
            using var scope = EventBus.BeginIsolatedScope(out _);
            var cfg = CloneSeasonConfig(enabled: true);
            var rules = new RuleModifierService(cfg);
            var eval = new CpuUtilityEvaluator();
            var mem = new AIMemoryStore(_db.Personalities, loadFromDisk: false);

            var mage = new HeroUnit(2, "Mưu", new CurrencyWallet(2), new HeroInventory(2, 4));
            var enemy = new HeroUnit(1, "Cọc", new CurrencyWallet(1), new HeroInventory(1, 4));
            HeroFactory.ConfigureHeroClass(mage, _db.GetClassConfig(HeroClassType.Mage));
            HeroFactory.ConfigureHeroClass(enemy, _db.GetClassConfig(HeroClassType.Warrior));
            mage.AttachRuleModifiers(rules);
            enemy.AttachRuleModifiers(rules);
            var units = new List<HeroUnit> { mage, enemy };
            var agent = new AIAgent(_db.Personalities[2], mage, mem.GetProfile(2), eval);

            // A. SkillDisabled -> NEVER chosen across 40 trials
            var banFire = MakeTempMod("ban_fire", RuleModifierCategory.Class, RuleModifierTags.None, null, null, false,
                new RuleEffect { EffectType = RuleEffectType.SkillDisabled, SkillFilter = CombatActionType.MageCastFire });
            rules.SetActiveModifiers(new[] { banFire });
            var rng = new System.Random(99);
            for (int t = 0; t < 40; t++)
            {
                mage.PrepareForRound();
                var cmd = agent.ChooseCombatAction(units, rng);
                Assert.AreNotEqual(CombatActionType.MageCastFire, cmd.ActionType, "Disabled skill MUST NEVER be selected by AI!");
            }

            // B. HealingMult = 0.5 -> Utility score for MageHealTarget drops strictly below baseline
            mage.PrepareForRound();
            mage.ApplyRawHpDamage(Mathf.RoundToInt(mage.MaxHp * 0.55f)); // Low HP so Mage wants to heal
            var healCmd = new CombatActionCommand { ActorAiId = mage.AiId, ActionType = CombatActionType.MageHealTarget, TargetAiIds = new List<int> { mage.AiId } };
            var list = new List<CombatActionCommand> { healCmd };

            rules.ClearAllModifiers();
            float baseHealScore = eval.EvaluateActions(mage, list, units, mem.GetProfile(2), _db.Personalities[2])[0];

            var thinBlood = cfg.FindModifierById("season_thin_blood");
            rules.SetActiveModifiers(new[] { thinBlood });
            float thinHealScore = eval.EvaluateActions(mage, list, units, mem.GetProfile(2), _db.Personalities[2])[0];
            Assert.Less(thinHealScore, baseHealScore * 0.65f,
                $"Under Mùa Máu Loãng (Heal x0.5), utility heal score ({thinHealScore:0.0}) must drop strongly below baseline ({baseHealScore:0.0}).");

            // C. Mùa Phản Trắc -> RuleBasedIntentProvider shifts betray_plan toward opportunistic!
            var prov = new RuleBasedIntentProvider();
            var bip = new HeroUnit(0, "Bíp", new CurrencyWallet(0), new HeroInventory(0, 4));
            HeroFactory.ConfigureHeroClass(bip, _db.GetClassConfig(HeroClassType.Paladin));
            var keo = new HeroUnit(3, "Keo", new CurrencyWallet(3), new HeroInventory(3, 4));
            HeroFactory.ConfigureHeroClass(keo, _db.GetClassConfig(HeroClassType.Archer));
            var agents = new List<AIAgent>
            {
                new(_db.Personalities[0], bip, mem.GetProfile(0), eval),
                new(_db.Personalities[1], enemy, mem.GetProfile(1), eval),
                agent,
                new(_db.Personalities[3], keo, mem.GetProfile(3), eval)
            };
            var slots = new List<KnownAiSlot> { new(0, "Bíp", true), new(1, "Cọc", true), new(2, "Mưu", true), new(3, "Keo", true) };

            var treachery = cfg.FindModifierById("season_treachery");
            int baseOpp = 0, treachOpp = 0;
            for (int i = 0; i < 60; i++)
            {
                rules.ClearAllModifiers();
                var ic1 = new IntentContext { SectionNumber = 2, RoundNumber = 2, AllAgents = agents, KnownSlots = slots, Config = _db.IntentConfig, Rng = new System.Random(1000 + i), IncludeDiplomacySchema = true, RuleModifiers = rules };
                var in1 = prov.BuildDeterministicIntent(agents[0], ic1);
                if (in1.diplomacy?.betray_plan?.trigger == "opportunistic") baseOpp++;

                rules.SetActiveModifiers(new[] { treachery });
                var ic2 = new IntentContext { SectionNumber = 2, RoundNumber = 2, AllAgents = agents, KnownSlots = slots, Config = _db.IntentConfig, Rng = new System.Random(1000 + i), IncludeDiplomacySchema = true, RuleModifiers = rules };
                var in2 = prov.BuildDeterministicIntent(agents[0], ic2);
                if (in2.diplomacy?.betray_plan?.trigger == "opportunistic") treachOpp++;
            }
            Assert.Greater(treachOpp, baseOpp, $"Mùa Phản Trắc should increase opportunistic betray plans (base={baseOpp}, treachery={treachOpp}).");

            UnityEngine.Object.DestroyImmediate(banFire);
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void Test04_SeasonDirector_NoRepeat_Exclusive_NetPowerCap_Determinism_CounterMeta()
        {
            using var scope = EventBus.BeginIsolatedScope(out var bus);
            var cfg = CloneSeasonConfig(enabled: true);
            var rules = new RuleModifierService(cfg);
            var dir = new SeasonDirector(cfg, rules, null, null, bus);

            // 1. Seed Determinism
            var hist = new List<SeasonHistoryRecord>
            {
                new() { SeasonNumber = 1, ModifierIds = new List<string> { "season_ranged_wind" } },
                new() { SeasonNumber = 2, ModifierIds = new List<string> { "season_pure_gold" } }
            };
            float[] balancedWr = { 0f, 0.25f, 0.25f, 0.25f, 0.25f };
            var planA = dir.PlanNextSeason(hist, balancedWr, default, new System.Random(777), nextSeasonNumber: 4);
            var planB = dir.PlanNextSeason(hist, balancedWr, default, new System.Random(777), nextSeasonNumber: 4);
            Assert.AreEqual(planA.ChosenModifiers.Count, planB.ChosenModifiers.Count);
            Assert.AreEqual(2, planA.ChosenModifiers.Count, "Season 4+ should pick 2 modifiers.");
            for (int i = 0; i < planA.ChosenModifiers.Count; i++)
            {
                Assert.AreEqual(planA.ChosenModifiers[i].Id, planB.ChosenModifiers[i].Id, "Same seed must produce identical SeasonPlan.");
            }

            // 2. Enforce NoRepeatSeasons=2, exclusiveWith, and NetPowerCap across 50 random rolls
            for (int s = 0; s < 50; s++)
            {
                var p = dir.PlanNextSeason(hist, balancedWr, default, new System.Random(500 + s), nextSeasonNumber: 4);
                var net = new float[4];
                for (int i = 0; i < p.ChosenModifiers.Count; i++)
                {
                    var m = p.ChosenModifiers[i];
                    Assert.AreNotEqual("season_ranged_wind", m.Id, "Must respect NoRepeatSeasons=2.");
                    Assert.AreNotEqual("season_pure_gold", m.Id, "Must respect NoRepeatSeasons=2.");
                    for (int j = i + 1; j < p.ChosenModifiers.Count; j++)
                    {
                        Assert.IsFalse(m.IsExclusiveWith(p.ChosenModifiers[j].Id), "Must never pair exclusiveWith modifiers.");
                        Assert.IsFalse(p.ChosenModifiers[j].IsExclusiveWith(m.Id), "Must never pair exclusiveWith modifiers.");
                    }
                    for (int c = 0; c < 4; c++) net[c] += m.GetClassDelta((HeroClassType)(c + 1));
                }
                for (int c = 0; c < 4; c++)
                {
                    Assert.LessOrEqual(Mathf.Abs(net[c]), cfg.NetPowerCap + 0.001f, $"NetPowerCap violated for class {c + 1}.");
                }
            }

            // 3. Counter-meta: when Archer dominates (38%) -> picks Archer-nerfing rules significantly more often!
            float[] archerDomWr = { 0f, 0.21f, 0.21f, 0.38f, 0.20f };
            int nerfsNormal = 0, nerfsCounter = 0;
            int dramaNormal = 0, dramaHighBoring = 0;
            var boringStats = new DramaStats { Rounds = 40, BoringHiepRate = 0.65f, AllianceRoundRate = 0.5f };
            var excitingStats = new DramaStats { Rounds = 40, BoringHiepRate = 0.15f, AllianceRoundRate = 0.5f };

            for (int s = 0; s < 120; s++)
            {
                var p1 = dir.PlanNextSeason(null, balancedWr, excitingStats, new System.Random(2000 + s), nextSeasonNumber: 2);
                var p2 = dir.PlanNextSeason(null, archerDomWr, excitingStats, new System.Random(2000 + s), nextSeasonNumber: 2);
                var p3 = dir.PlanNextSeason(null, balancedWr, boringStats, new System.Random(2000 + s), nextSeasonNumber: 2);

                if (p1.ChosenModifiers[0].GetClassDelta(HeroClassType.Archer) < -0.02f) nerfsNormal++;
                if (p2.ChosenModifiers[0].GetClassDelta(HeroClassType.Archer) < -0.02f) nerfsCounter++;
                if ((p1.ChosenModifiers[0].Tags & RuleModifierTags.Drama) != 0) dramaNormal++;
                if ((p3.ChosenModifiers[0].Tags & RuleModifierTags.Drama) != 0) dramaHighBoring++;
            }
            Assert.Greater(nerfsCounter, nerfsNormal, $"Counter-meta must pick Archer-nerf modifiers more often (normal={nerfsNormal}, dom={nerfsCounter}).");
            Assert.Greater(dramaHighBoring, dramaNormal, $"High BoringHiepRate must boost Drama-tag modifiers (normal={dramaNormal}, boring={dramaHighBoring}).");

            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void Test05_SeasonTransitionHooks_ConfidenceDecay_PartialExpReset_TrustRegression_CoreMilestonesIntact()
        {
            using var scope = EventBus.BeginIsolatedScope(out var bus);
            var cfg = CloneSeasonConfig(enabled: true, sectionsPerSeason: 1);
            // Replace modifier pool with 1 deterministic modifier affecting ONLY Warrior & Archer (Mage & Paladin delta = 0!)
            var customMod = MakeTempMod("mod_war_arc_only", RuleModifierCategory.Class, RuleModifierTags.None,
                new[] { -0.10f, 0f, +0.10f, 0f }, Array.Empty<string>(), false,
                new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, SourceFilter = DamageSourceFilter.Ranged, Value = 1.08f });
            cfg.SeasonModifiers.Clear();
            cfg.SeasonModifiers.Add(customMod);

            var mem = new AIMemoryStore(_db.Personalities, loadFromDisk: false);
            var rules = new RuleModifierService(cfg);
            var om = new OpponentModelService(_db.OpponentModelConfig, mem, bus);
            var dir = new SeasonDirector(cfg, rules, mem, null, bus);
            dir.InitializeOriginSeason(1, emitEvent: false, seed: 123);

            // Seed opponent model samples, class experience, trust, and a Core Milestone
            var oppRec = mem.GetProfile(0).GetOrCreateOpponent(1);
            oppRec.TrustScore = -0.80f;
            oppRec.BehaviorModel.EnsureInitialized();
            oppRec.BehaviorModel.Observe(OpponentFeature.HitLowestHp, true, 50f);
            oppRec.BehaviorModel.Observe(OpponentFeature.HitLowestHp, true, 50f);
            oppRec.BehaviorModel.Observe(OpponentFeature.HitLowestHp, true, 50f);
            oppRec.BehaviorModel.Observe(OpponentFeature.HitLowestHp, true, 50f);
            float preEffSamples = oppRec.BehaviorModel.GetSamples(OpponentFeature.HitLowestHp);

            // Give AI 0 strong experience on Warrior (affected) AND Mage (unaffected)
            var warExp = mem.GetProfile(0).GetOrCreateClassExperience(HeroClassType.Warrior);
            warExp.RoundsPlayed = 20; warExp.RoundsWon = 18; // 90% WR
            var mageExp = mem.GetProfile(0).GetOrCreateClassExperience(HeroClassType.Mage);
            mageExp.RoundsPlayed = 20; mageExp.RoundsWon = 18; // 90% WR

            var milestone = new EpisodicMemoryEntry
            {
                SectionNumber = 1, EventType = EpisodicEventType.TradeBetrayed,
                OtherAiId = 2, OtherName = "Mưu", Summary = "Mưu đã phản bội tôi ở Vòng 1!", EmotionalWeight = -0.95f
            };
            mem.GetProfile(0).TryPinCoreMilestone(milestone);
            int preMilestones = mem.GetProfile(0).CoreMilestones.Count;

            // Trigger season transition!
            bool switched = dir.OnSectionCompleted(0, null, default, opponentModel: om);
            Assert.IsTrue(switched, "Season should switch after completing SectionsPerSeason=1.");

            // 1. OpponentModel confidence decayed!
            float postEffSamples = oppRec.BehaviorModel.GetSamples(OpponentFeature.HitLowestHp);
            Assert.Less(postEffSamples, preEffSamples * 0.65f, "OnRuleChange must decay opponent model sample strength.");

            // 2. ClassExperience pulled toward neutral ONLY for affected class (Warrior), untouched for Mage!
            Assert.Less(warExp.RoundsPlayed, 20, "Affected class (Warrior) experience should be partially reset.");
            Assert.Less(warExp.WinRate, 0.85f, "Affected class (Warrior) win rate should pull toward 0.5.");
            Assert.AreEqual(20, mageExp.RoundsPlayed, "Unaffected class (Mage) experience MUST stay untouched!");
            Assert.AreEqual(18, mageExp.RoundsWon, "Unaffected class (Mage) wins MUST stay untouched!");

            // 3. TrustMatrix regressed gently toward 0
            Assert.AreEqual(-0.80f * (1f - cfg.SeasonTrustRegression), oppRec.TrustScore, 0.01f, "Trust must regress gently toward 0.");

            // 4. CoreMilestones 100% preserved!
            Assert.AreEqual(preMilestones, mem.GetProfile(0).CoreMilestones.Count, "CoreMilestones MUST remain intact across seasons.");
            Assert.AreEqual(milestone.Summary, mem.GetProfile(0).CoreMilestones[0].Summary);

            om.Dispose();
            UnityEngine.Object.DestroyImmediate(customMod);
            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void Test06_MidSeasonSaveRestore_AndLegacyMigrationToOriginSeason()
        {
            using var scope = EventBus.BeginIsolatedScope(out var bus);
            var cfg = CloneSeasonConfig(enabled: true, sectionsPerSeason: 5);
            var forbidden = cfg.FindModifierById("season_forbidden_art");
            Assert.IsNotNull(forbidden);

            var rulesA = new RuleModifierService(cfg);
            var dirA = new SeasonDirector(cfg, rulesA, null, null, bus);
            // Force Season 2 with Mùa Cấm Thuật (SkillRandomDisabled)
            cfg.SeasonModifiers.Clear();
            cfg.SeasonModifiers.Add(forbidden);
            cfg.SectionsPerSeason = 1;
            dirA.InitializeOriginSeason(1, emitEvent: false, seed: 31337);
            dirA.OnSectionCompleted(1, null, default);
            Assert.AreEqual(2, dirA.State.SeasonNumber);
            CombatActionType rolledSkill = dirA.State.RolledDisabledSkill;
            Assert.AreNotEqual(CombatActionType.BasicAttack, rolledSkill, "Mùa Cấm Thuật must roll a real disabled skill.");
            Assert.IsTrue(rulesA.IsSkillDisabled(rolledSkill));

            // Serialize mid-season state!
            string json = dirA.SerializeStateJson();

            // Restore into a brand new SeasonDirector + RuleModifierService
            var rulesB = new RuleModifierService(cfg);
            var dirB = new SeasonDirector(cfg, rulesB, null, null, bus);
            dirB.RestoreOrMigrateState(json, currentSection: 2);

            Assert.AreEqual(dirA.State.SeasonNumber, dirB.State.SeasonNumber);
            Assert.AreEqual(dirA.State.SeasonName, dirB.State.SeasonName);
            Assert.AreEqual(rolledSkill, dirB.State.RolledDisabledSkill, "Rolled SkillRandomDisabled must restore identically!");
            Assert.IsTrue(rulesB.IsSkillDisabled(rolledSkill), "Restored RuleModifierService must still disable exact rolled skill!");
            Assert.AreEqual(dirA.State.RngSeed, dirB.State.RngSeed);
            Assert.AreEqual(dirA.State.RngStepCount, dirB.State.RngStepCount);

            // Legacy save migration (empty SeasonStateJson) -> "Mùa 1: Khởi Nguyên" with 0 modifiers!
            var rulesC = new RuleModifierService(cfg);
            var dirC = new SeasonDirector(cfg, rulesC, null, null, bus);
            dirC.RestoreOrMigrateState(string.Empty, currentSection: 7);
            Assert.AreEqual(1, dirC.State.SeasonNumber);
            Assert.AreEqual("Mùa 1: Khởi Nguyên", dirC.State.SeasonName);
            Assert.AreEqual(7, dirC.State.SectionInSeason);
            Assert.AreEqual(0, rulesC.ActiveModifiers.Count);

            UnityEngine.Object.DestroyImmediate(cfg);
        }

        [Test]
        public void Test07_PerModifier100RoundSimulation_All12SeasonModifiers()
        {
            // Baseline 100+ rounds (no modifier) so we can verify directional delta signs!
            var baseSum = HeadlessArenaSimulator.Run(_db, new HeadlessSimOptions
            {
                Seed = 4040, Sections = 22, MaxTurnsPerRound = 60,
                EnableEconomy = true, EnableTrades = true, EnableDiplomacy = true, EnableIntents = true,
                EnableOpponentModeling = true, EnableDramaMetrics = false, PersistMemoryAcrossSections = false
            });
            var baseRates = new float[5];
            for (int c = 1; c <= 4; c++) baseRates[c] = (float)baseSum.RoundWinsByClass[c] / Math.Max(1, baseSum.TotalRounds);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[Part 4 Per-Modifier 100-Round Matrix] Baseline ({baseSum.TotalRounds}r): War={baseRates[1]*100:0.0}% Mage={baseRates[2]*100:0.0}% Arc={baseRates[3]*100:0.0}% Pal={baseRates[4]*100:0.0}%");

            int signMatches = 0, signChecks = 0;
            for (int i = 0; i < _db.SeasonConfig.SeasonModifiers.Count; i++)
            {
                var mod = _db.SeasonConfig.SeasonModifiers[i];
                var sum = HeadlessArenaSimulator.Run(_db, new HeadlessSimOptions
                {
                    Seed = 4100 + i * 37,
                    Sections = 22, // ~110-125 rounds each (>= 100 rounds per SPEC 4.9 #7)
                    MaxTurnsPerRound = 60,
                    EnableEconomy = true, EnableTrades = true, EnableDiplomacy = true, EnableIntents = true,
                    EnableOpponentModeling = true, EnableDramaMetrics = false, PersistMemoryAcrossSections = false,
                    FixedModifiersOverride = new[] { mod }
                });

                Assert.GreaterOrEqual(sum.TotalRounds, 100, $"Modifier {mod.Id} should run >= 100 rounds.");
                Assert.AreEqual(0, sum.MaxTurnLimitHits, $"Modifier {mod.Id} must not hit turn limit!");

                float wrWar = (float)sum.RoundWinsByClass[(int)HeroClassType.Warrior] / sum.TotalRounds;
                float wrMage = (float)sum.RoundWinsByClass[(int)HeroClassType.Mage] / sum.TotalRounds;
                float wrArc = (float)sum.RoundWinsByClass[(int)HeroClassType.Archer] / sum.TotalRounds;
                float wrPal = (float)sum.RoundWinsByClass[(int)HeroClassType.Paladin] / sum.TotalRounds;
                float[] wrs = { 0f, wrWar, wrMage, wrArc, wrPal };

                sb.AppendLine($"  - {mod.DisplayName} ({sum.TotalRounds}r): War={wrWar*100:0.0}% Mage={wrMage*100:0.0}% Arc={wrArc*100:0.0}% Pal={wrPal*100:0.0}% (Stalls={sum.MaxTurnLimitHits})");

                for (int c = 1; c <= 4; c++)
                {
                    Assert.GreaterOrEqual(wrs[c], 0.12f, $"Modifier {mod.Id} class {(HeroClassType)c} fell below 12% ({wrs[c]*100:0.1}%).");
                    Assert.LessOrEqual(wrs[c], 0.40f, $"Modifier {mod.Id} class {(HeroClassType)c} exceeded 40% ({wrs[c]*100:0.1}%).");

                    float declared = mod.GetClassDelta((HeroClassType)c);
                    if (Mathf.Abs(declared) >= 0.05f)
                    {
                        signChecks++;
                        float measuredDelta = wrs[c] - baseRates[c];
                        if (Mathf.Sign(measuredDelta) == Mathf.Sign(declared)) signMatches++;
                    }
                }
            }

            Debug.Log(sb.ToString());
            if (signChecks > 0)
            {
                Debug.Log($"[Part 4] Declared vs Measured ClassPowerDelta sign match: {signMatches}/{signChecks}");
                Assert.GreaterOrEqual((float)signMatches / signChecks, 0.65f,
                    $"Majority of strong ClassPowerDelta signs should match measured 100-round shift ({signMatches}/{signChecks}).");
            }
        }

        [Test]
        public void Test08_SixSeasonRotationSimulation_BalanceAndDramaVsBaseline()
        {
            // Baseline (Seasons OFF) over 24 sections (~140 rounds)
            var baseSum = HeadlessArenaSimulator.Run(_db, new HeadlessSimOptions
            {
                Seed = 8080, Sections = 24, MaxTurnsPerRound = 60,
                EnableEconomy = true, EnableTrades = true, EnableDiplomacy = true, EnableIntents = true,
                EnableOpponentModeling = true, EnableDramaMetrics = true, EnableSeasons = false,
                PersistMemoryAcrossSections = true
            });

            // 6-Season Rotation (SectionsPerSeason = 4 -> 24 sections = 6 full seasons!)
            var rotCfg = CloneSeasonConfig(enabled: true, sectionsPerSeason: 4, eventChance: 0.35f);
            var rotSum = HeadlessArenaSimulator.Run(_db, new HeadlessSimOptions
            {
                Seed = 8080, Sections = 24, MaxTurnsPerRound = 60,
                EnableEconomy = true, EnableTrades = true, EnableDiplomacy = true, EnableIntents = true,
                EnableOpponentModeling = true, EnableDramaMetrics = true, EnableSeasons = true,
                SeasonConfigOverride = rotCfg, PersistMemoryAcrossSections = true
            });

            Assert.AreEqual(6, rotSum.CompletedSeasons.Count, "24 sections at 4 sections/season must complete exactly 6 seasons.");
            Assert.AreEqual(0, rotSum.MaxTurnLimitHits, "6-season rotation must have 0 turn-limit stalls.");

            float wrWar = (float)rotSum.RoundWinsByClass[(int)HeroClassType.Warrior] / rotSum.TotalRounds;
            float wrMage = (float)rotSum.RoundWinsByClass[(int)HeroClassType.Mage] / rotSum.TotalRounds;
            float wrArc = (float)rotSum.RoundWinsByClass[(int)HeroClassType.Archer] / rotSum.TotalRounds;
            float wrPal = (float)rotSum.RoundWinsByClass[(int)HeroClassType.Paladin] / rotSum.TotalRounds;

            Debug.Log($"[Part 4 6-Season Rotation ({rotSum.TotalRounds} rounds)] " +
                      $"Class WR: War={wrWar*100:0.0}%, Mage={wrMage*100:0.0}%, Arc={wrArc*100:0.0}%, Pal={wrPal*100:0.0}% | " +
                      $"Drama: {rotSum.DramaStats.MeanDramaScore:0.0} vs Base {baseSum.DramaStats.MeanDramaScore:0.0} | " +
                      $"BoringRate: {rotSum.DramaStats.BoringHiepRate*100:0.0}% vs Base {baseSum.DramaStats.BoringHiepRate*100:0.0}% | " +
                      $"AllianceRate: {rotSum.DramaStats.AllianceRoundRate*100:0.0}%");

            // SPEC 4.9 #8: All 4 classes mean win rate within [20%, 30%]!
            Assert.That(wrWar, Is.InRange(0.20f, 0.30f), $"Warrior WR {wrWar*100:0.1}% outside [20%,30%].");
            Assert.That(wrMage, Is.InRange(0.20f, 0.30f), $"Mage WR {wrMage*100:0.1}% outside [20%,30%].");
            Assert.That(wrArc, Is.InRange(0.20f, 0.30f), $"Archer WR {wrArc*100:0.1}% outside [20%,30%].");
            Assert.That(wrPal, Is.InRange(0.20f, 0.30f), $"Paladin WR {wrPal*100:0.1}% outside [20%,30%].");

            // SPEC 4.9 #8 soft assert: BoringHiepRate not worse than baseline by > 5 percentage points
            Assert.LessOrEqual(rotSum.DramaStats.BoringHiepRate, baseSum.DramaStats.BoringHiepRate + 0.05f,
                "BoringHiepRate must not degrade by more than 5 percentage points vs baseline.");

            UnityEngine.Object.DestroyImmediate(rotCfg);
        }

        [Test]
        public void Test09_KnowledgeObsolescence_PredictionAccuracyDropsAndRecoversAfterSeasonSwitch()
        {
            // SPEC 4.9 #9: Learn opponent behavior under Season A -> switch Season (OnRuleChange + opponent adapts tactic) ->
            // PredictionAccuracy drops right after the switch, then recovers as AI re-learns!
            using var scope = EventBus.BeginIsolatedScope(out var bus);
            var cfg = CloneSeasonConfig(enabled: true, sectionsPerSeason: 1);
            var mem = new AIMemoryStore(_db.Personalities, loadFromDisk: false);
            var omCfg = UnityEngine.Object.Instantiate(_db.OpponentModelConfig);
            omCfg.EnableOpponentModeling = true;
            var units = new List<HeroUnit>();
            for (int i = 0; i < 4; i++)
            {
                var h = new HeroUnit(i, _db.Personalities[i].DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, _db.GetClassConfig((HeroClassType)(i + 1)));
                units.Add(h);
            }
            var om = new OpponentModelService(omCfg, mem, bus, unitsProvider: () => units);

            // Season 1: Bot 1 consistently hunts Lowest-HP unit (AI 2 at 20% HP, while AI 3 is leader with 2 wins)
            void SetBoard()
            {
                foreach (var u in units) { u.PrepareForRound(); u.RoundWins = 0; }
                units[2].ApplyRawHpDamage(Mathf.RoundToInt(units[2].MaxHp * 0.78f)); // Lowest HP = AI 2
                units[3].RoundWins = 2;                                              // Leader = AI 3
                om.OnRoundStarted();
            }

            for (int step = 0; step < 25; step++)
            {
                SetBoard();
                om.Predict(0, 1, units);
                bus.Publish(new CombatActionExecutedEvent { ActorAiId = 1, TargetAiIds = new[] { 2 }, ActionType = CombatActionType.BasicAttack });
            }
            float accPeakSeason1 = om.GetModel(0, 1).AccuracyPercentEma;
            Assert.Greater(accPeakSeason1, 0.75f, $"AI 0 must learn Bot 1 well in Season 1 (acc={accPeakSeason1:0.00}).");

            // Season Switch! Call SeasonDirector transition hook (OnRuleChange(0.5)) AND Bot 1 adapts to Leader-bashing under new rules!
            om.OnRuleChange(cfg.SeasonChangeConfidenceDecay);
            float minAccRightAfterSwitch = 1f;
            for (int step = 0; step < 6; step++)
            {
                SetBoard();
                om.Predict(0, 1, units);
                bus.Publish(new CombatActionExecutedEvent { ActorAiId = 1, TargetAiIds = new[] { 3 }, ActionType = CombatActionType.BasicAttack });
                float a = om.GetModel(0, 1).AccuracyPercentEma;
                if (a < minAccRightAfterSwitch) minAccRightAfterSwitch = a;
            }
            Assert.Less(minAccRightAfterSwitch, accPeakSeason1 - 0.12f,
                $"PredictionAccuracy must drop right after Season change (peak={accPeakSeason1:0.00}, postDrop={minAccRightAfterSwitch:0.00}).");

            // Continue playing 24 more observations under Season 2 -> AI re-learns and PredictionAccuracy recovers!
            for (int step = 0; step < 24; step++)
            {
                SetBoard();
                om.Predict(0, 1, units);
                bus.Publish(new CombatActionExecutedEvent { ActorAiId = 1, TargetAiIds = new[] { 3 }, ActionType = CombatActionType.BasicAttack });
            }
            float accRecoveredSeason2 = om.GetModel(0, 1).AccuracyPercentEma;
            Debug.Log($"[Part 4 Knowledge Obsolescence] Peak S1={accPeakSeason1*100:0.0}% -> Post-Switch Dip={minAccRightAfterSwitch*100:0.0}% -> Recovered S2={accRecoveredSeason2*100:0.0}%");
            Assert.Greater(accRecoveredSeason2, minAccRightAfterSwitch + 0.12f,
                $"PredictionAccuracy must recover after re-learning under Season 2 (dip={minAccRightAfterSwitch:0.00}, recovered={accRecoveredSeason2:0.00}).");

            om.Dispose();
            UnityEngine.Object.DestroyImmediate(omCfg);
            UnityEngine.Object.DestroyImmediate(cfg);
        }
    }
}
