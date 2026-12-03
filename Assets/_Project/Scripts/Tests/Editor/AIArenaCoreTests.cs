using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.Combat;
using AIArena.Data;
using AIArena.Economy;
using NUnit.Framework;
using UnityEngine;

namespace AIArena.Tests
{
    public sealed class AIArenaCoreTests
    {
        private GameRulesConfig _rules;
        private EconomyConfig _economy;
        private CombatResolver _resolver;

        [SetUp]
        public void SetUp()
        {
            _rules = ScriptableObject.CreateInstance<GameRulesConfig>();
            _rules.BaseCritChance = 0f; // Deterministic combat math tests
            _rules.DefenseScale = 50f;
            _economy = ScriptableObject.CreateInstance<EconomyConfig>();
            _resolver = new CombatResolver(_rules);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_rules);
            UnityEngine.Object.DestroyImmediate(_economy);
        }

        [Test]
        public void Paladin_ShieldLasts3Rounds_BasicAttackUnchanged_AndExactDetonationFormula()
        {
            var palCfg = CreateClass(HeroClassType.Paladin, hp: 200, atk: 20, def: 10);
            var warCfg = CreateClass(HeroClassType.Warrior, hp: 150, atk: 30, def: 0);

            var pal = CreateUnit(0, "Pal", palCfg);
            var e1 = CreateUnit(1, "E1", warCfg);
            var e2 = CreateUnit(2, "E2", warCfg);
            var e3 = CreateUnit(3, "E3", warCfg);
            var all = new List<HeroUnit> { pal, e1, e2, e3 };
            var rng = new System.Random(42);

            // 0. Verify Paladin no longer has Heal skill!
            var initialAvail = pal.Behavior.GetAvailableActions(pal, new List<HeroUnit> { e1, e2, e3 });
            Assert.IsFalse(initialAvail.Exists(a => a.ActionType == CombatActionType.PaladinHealTarget),
                "Paladin must NOT have Heal ability after rebalance.");

            // 1. Measure basic attack damage WITHOUT shield
            int hpBefore = e1.CurrentHp;
            pal.Behavior.ExecuteAction(pal, CombatActionCommand.CreateBasicAttack(0, 1), all, _resolver, rng);
            int dmgWithoutShield = hpBefore - e1.CurrentHp;

            // 2. Raise shield -> lasts 3 rounds, cannot recast while active
            pal.Behavior.ExecuteAction(pal, new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.PaladinRaiseShield }, all, _resolver, rng);
            Assert.IsTrue(pal.IsShieldActive);
            Assert.AreEqual(3, pal.ShieldRemainingRounds);
            var availWhileShielded = pal.Behavior.GetAvailableActions(pal, new List<HeroUnit> { e1, e2, e3 });
            Assert.IsFalse(availWhileShielded.Exists(a => a.ActionType == CombatActionType.PaladinRaiseShield));

            // 3. Measure basic attack damage WITH shield -> must be IDENTICAL!
            int hpBefore2 = e1.CurrentHp;
            pal.Behavior.ExecuteAction(pal, CombatActionCommand.CreateBasicAttack(0, 1), all, _resolver, rng);
            int dmgWithShield = hpBefore2 - e1.CurrentHp;
            Assert.AreEqual(dmgWithoutShield, dmgWithShield, "Paladin basic attack damage must not change when shielded.");

            // 4. Two distinct attackers hit Paladin's shield: total absorbed = D1 + D2
            int d1 = _resolver.DealDamage(e1, pal, 40f, rng, armorPierce: 1f, canCrit: false);
            int d2 = _resolver.DealDamage(e2, pal, 40f, rng, armorPierce: 1f, canCrit: false);
            int expectedTotal = d1 + d2;
            Assert.AreEqual(expectedTotal, pal.ShieldAbsorbedDamage);
            Assert.AreEqual(2, pal.ShieldAttackerIds.Count);

            // 5. Tick 3 turn starts -> detonates on 3rd tick with exact formula: TotalTaken / DistinctAttackers
            //    Direct shield attackers (e1, e2) take 100% reflection; non-attacker (e3) takes reduced 35% FFA shockwave!
            pal.Behavior.OnTurnStart(pal, all, _resolver, rng); // 2 left
            Assert.IsTrue(pal.IsShieldActive);
            pal.Behavior.OnTurnStart(pal, all, _resolver, rng); // 1 left
            Assert.IsTrue(pal.IsShieldActive);

            int e1HpBeforeBoom = e1.CurrentHp;
            int e3HpBeforeBoom = e3.CurrentHp;
            pal.Behavior.OnTurnStart(pal, all, _resolver, rng); // 0 left -> DETONATE!
            Assert.IsFalse(pal.IsShieldActive);

            int expectedDirect = Mathf.RoundToInt((expectedTotal / 2f) * palCfg.PaladinShieldDetonationMultiplier);
            int expectedSplash = Mathf.RoundToInt((expectedTotal / 2f) * palCfg.PaladinShieldDetonationMultiplier * palCfg.PaladinNonAttackerDetonationRatio);
            Assert.AreEqual(expectedDirect, e1HpBeforeBoom - e1.CurrentHp,
                "Direct shield attacker must take exact (TotalDamageTaken / DistinctAttackers) * Multiplier.");
            Assert.AreEqual(expectedSplash, e3HpBeforeBoom - e3.CurrentHp,
                "Non-attacker who avoided the shield must only take reduced FFA shockwave damage.");
        }

        [Test]
        public void Warrior_MissingHpScaling_Lifesteal_And_BerserkBelow50Percent()
        {
            var warCfg = CreateClass(HeroClassType.Warrior, hp: 100, atk: 20, def: 0);
            var dummyCfg = CreateClass(HeroClassType.Archer, hp: 200, atk: 10, def: 0);

            var war = CreateUnit(0, "War", warCfg);
            var e1 = CreateUnit(1, "E1", dummyCfg);
            var e2 = CreateUnit(2, "E2", dummyCfg);
            var all = new List<HeroUnit> { war, e1, e2 };
            var rng = new System.Random(1);

            Assert.IsFalse(war.IsBerserk);
            int fullHpDmg = e1.CurrentHp;
            war.Behavior.ExecuteAction(war, CombatActionCommand.CreateBasicAttack(0, 1), all, _resolver, rng);
            fullHpDmg -= e1.CurrentHp;

            // Drop Warrior to 40% HP -> Berserk unlocks!
            war.ApplyRawHpDamage(60);
            Assert.IsTrue(war.IsBerserk);

            var actions = war.Behavior.GetAvailableActions(war, new List<HeroUnit> { e1, e2 });
            Assert.IsTrue(actions.Exists(a => a.ActionType == CombatActionType.WarriorSplitAttack));

            // Single attack deals MORE damage when missing HP + lifesteals HP back!
            int hpBeforeLifesteal = war.CurrentHp;
            int e1Before = e1.CurrentHp;
            war.Behavior.ExecuteAction(war, CombatActionCommand.CreateBasicAttack(0, 1), all, _resolver, rng);
            int lowHpDmg = e1Before - e1.CurrentHp;
            Assert.Greater(lowHpDmg, fullHpDmg, "Warrior damage must increase per missing HP.");
            Assert.Greater(war.CurrentHp, hpBeforeLifesteal, "Warrior must lifesteal on hit.");
        }

        [Test]
        public void Mage_ChannelComboSkipsTurnAndUnleashesNextTurn()
        {
            var mageCfg = CreateClass(HeroClassType.Mage, hp: 100, atk: 20, def: 0, maxMana: 100);
            var targetCfg = CreateClass(HeroClassType.Warrior, hp: 300, atk: 10, def: 0);

            var mage = CreateUnit(0, "Mage", mageCfg);
            var target = CreateUnit(1, "Target", targetCfg);
            var all = new List<HeroUnit> { mage, target };
            var rng = new System.Random(7);

            int hpBefore = target.CurrentHp;
            var channelCmd = new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.MageChannelCombo,
                TargetAiIds = new List<int> { 1 },
                ComboElements = new List<MageElement> { MageElement.Fire, MageElement.Lightning }
            };

            mage.Behavior.ExecuteAction(mage, channelCmd, all, _resolver, rng);
            Assert.IsTrue(mage.IsChannelingCombo);
            Assert.AreEqual(hpBefore, target.CurrentHp, "Channeling turn deals no immediate damage.");
            Assert.Less(mage.CurrentMana, 100, "Channeling spends mana.");

            // Next turn start automatically releases combo and consumes the turn!
            bool consumed = mage.Behavior.OnTurnStart(mage, all, _resolver, rng);
            Assert.IsTrue(consumed);
            Assert.IsFalse(mage.IsChannelingCombo);
            Assert.Less(target.CurrentHp, hpBefore - 30, "Channeled 2-spell combo must unleash amplified damage.");
        }

        [Test]
        public void Archer_MultiShotHits3Targets_AndSnipeHits1Hard()
        {
            var arcCfg = CreateClass(HeroClassType.Archer, hp: 100, atk: 20, def: 0);
            var arc = CreateUnit(0, "Arc", arcCfg);
            var e1 = CreateUnit(1, "E1", arcCfg);
            var e2 = CreateUnit(2, "E2", arcCfg);
            var e3 = CreateUnit(3, "E3", arcCfg);
            var all = new List<HeroUnit> { arc, e1, e2, e3 };
            var rng = new System.Random(9);

            var multi = new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.ArcherMultiShot,
                TargetAiIds = new List<int> { 1, 2, 3 }
            };
            arc.Behavior.ExecuteAction(arc, multi, all, _resolver, rng);
            Assert.Less(e1.CurrentHp, 100);
            Assert.Less(e2.CurrentHp, 100);
            Assert.Less(e3.CurrentHp, 100);

            int e1BeforeSnipe = e1.CurrentHp;
            var snipe = new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.ArcherSnipeShot,
                TargetAiIds = new List<int> { 1 }
            };
            arc.Behavior.ExecuteAction(arc, snipe, all, _resolver, rng);
            Assert.Greater(e1BeforeSnipe - e1.CurrentHp, 30, "Snipe must deal heavy single-target damage.");
        }

        [Test]
        public void Weapon_WrongClassGrantsOnlyHp_MatchedClassGrantsFullStats()
        {
            var warCfg = CreateClass(HeroClassType.Warrior, hp: 100, atk: 15, def: 5);
            var staff = ScriptableObject.CreateInstance<WeaponConfig>();
            staff.WeaponType = WeaponType.Staff;
            staff.RequiredClass = HeroClassType.Mage;
            staff.HpBonus = 25;
            staff.AttackBonus = 18;
            staff.DefenseBonus = 9;

            var sword = ScriptableObject.CreateInstance<WeaponConfig>();
            sword.WeaponType = WeaponType.Sword;
            sword.RequiredClass = HeroClassType.Warrior;
            sword.HpBonus = 20;
            sword.AttackBonus = 12;
            sword.DefenseBonus = 4;

            var war = CreateUnit(0, "War", warCfg);
            war.Inventory.Equip(staff, war.ClassType);
            war.RecalculateMaxVitals(true);

            Assert.IsFalse(war.IsWeaponClassMatched);
            Assert.AreEqual(125, war.MaxHp, "Wrong-class weapon MUST grant HP.");
            Assert.AreEqual(15, war.EffectiveAttack, "Wrong-class weapon MUST NOT grant ATK.");
            Assert.AreEqual(5, war.EffectiveDefense, "Wrong-class weapon MUST NOT grant DEF.");

            war.Inventory.Equip(sword, war.ClassType);
            war.RecalculateMaxVitals(true);
            Assert.IsTrue(war.IsWeaponClassMatched);
            Assert.AreEqual(120, war.MaxHp);
            Assert.AreEqual(27, war.EffectiveAttack);
            Assert.AreEqual(9, war.EffectiveDefense);

            UnityEngine.Object.DestroyImmediate(staff);
            UnityEngine.Object.DestroyImmediate(sword);
        }

        [Test]
        public void LegendaryPity_StartsAt1Percent_IncrementsBy0Point5_ResetsOnHit()
        {
            var pity = new LegendaryPityTracker(_economy);
            Assert.AreEqual(1.0f, pity.CurrentLegendaryPercent, 0.001f);

            pity.RecordRollOutcome(ItemRarity.Common);
            Assert.AreEqual(1.5f, pity.CurrentLegendaryPercent, 0.001f);

            pity.RecordRollOutcome(ItemRarity.Epic);
            Assert.AreEqual(2.0f, pity.CurrentLegendaryPercent, 0.001f);

            pity.RecordRollOutcome(ItemRarity.Legendary);
            Assert.AreEqual(1.0f, pity.CurrentLegendaryPercent, 0.001f);
        }

        [Test]
        public void CurrencyWallet_VCoinExchange1To10_AndSectionResetPreservesVCoin()
        {
            var wallet = new CurrencyWallet(0, initialVCoin: 0);
            wallet.ResetSectionCoin(10);
            wallet.AddVCoin(10);

            Assert.IsTrue(wallet.TryExchangeVCoinToCoin(2, 10));
            Assert.AreEqual(8, wallet.VCoin);
            Assert.AreEqual(30, wallet.Coin);

            wallet.ResetSectionCoin(10);
            Assert.AreEqual(10, wallet.Coin);
            Assert.AreEqual(8, wallet.VCoin, "VCoin must persist across sections.");
        }

        [Test]
        public void CpuAndGpuEvaluatorFallback_RespectsShieldTrapAndReturnsValidScores()
        {
            var warCfg = CreateClass(HeroClassType.Warrior, hp: 120, atk: 20, def: 5);
            var palCfg = CreateClass(HeroClassType.Paladin, hp: 160, atk: 12, def: 10);

            var war = CreateUnit(0, "War", warCfg);
            var pal = CreateUnit(1, "Pal", palCfg);
            var arc = CreateUnit(2, "Arc", CreateClass(HeroClassType.Archer, hp: 90, atk: 18, def: 3));
            pal.IsShieldActive = true;
            pal.ShieldRemainingRounds = 1;
            pal.ShieldAbsorbedDamage = 40;

            var all = new List<HeroUnit> { war, pal, arc };
            var candidates = war.Behavior.GetAvailableActions(war, new List<HeroUnit> { pal, arc });

            // Null ComputeShader exercises safe CPU fallback cleanly on any machine
            using var evaluator = new GpuMonteCarloEvaluator(null);
            float[] scores = evaluator.EvaluateActions(war, candidates, all, new AiPersistentProfile { AiId = 0 }, null);

            Assert.AreEqual(candidates.Count, scores.Length);
            int palIdx = candidates.FindIndex(c => c.TargetAiIds.Contains(1));
            int arcIdx = candidates.FindIndex(c => c.TargetAiIds.Contains(2));
            Assert.Greater(scores[arcIdx], scores[palIdx], "AI should avoid hitting a charged Paladin shield when another target exists.");
        }

        [Test]
        public void EventBus_UnsubscribeDuringPublish_IsSafe_AndStopsSubsequentDelivery()
        {
            var bus = new AIArena.Core.EventBus();
            int firstCalls = 0;
            int secondCalls = 0;
            Action<AIArena.Core.SectionChangedEvent> first = null;
            first = e =>
            {
                firstCalls++;
                bus.Unsubscribe(first);
            };
            Action<AIArena.Core.SectionChangedEvent> second = e => secondCalls++;

            bus.Subscribe(first);
            bus.Subscribe(second);

            bus.Publish(new AIArena.Core.SectionChangedEvent { SectionNumber = 1 });
            bus.Publish(new AIArena.Core.SectionChangedEvent { SectionNumber = 2 });

            Assert.AreEqual(1, firstCalls, "Unsubscribed handler must only run once.");
            Assert.AreEqual(2, secondCalls, "Remaining handler must still run safely on both publishes.");
        }

        [Test]
        public void ShieldDetonationLearning_OnlyTargetsWhoActuallyTookDamageLearn()
        {
            var p0 = ScriptableObject.CreateInstance<AIPersonalityConfig>(); p0.AiId = 0;
            var p1 = ScriptableObject.CreateInstance<AIPersonalityConfig>(); p1.AiId = 1;
            var p2 = ScriptableObject.CreateInstance<AIPersonalityConfig>(); p2.AiId = 2;
            var store = new AIMemoryStore(new[] { p0, p1, p2 }, loadFromDisk: false);

            float before1 = store.GetProfile(1).Weights.ShieldRespectWeight;
            float before2 = store.GetProfile(2).Weights.ShieldRespectWeight;

            // Only AI #1 took detonation damage; AI #2 did not
            store.LearnFromShieldDetonationHit(1, 25);

            Assert.Greater(store.GetProfile(1).Weights.ShieldRespectWeight, before1);
            Assert.AreEqual(before2, store.GetProfile(2).Weights.ShieldRespectWeight, 0.0001f);

            UnityEngine.Object.DestroyImmediate(p0);
            UnityEngine.Object.DestroyImmediate(p1);
            UnityEngine.Object.DestroyImmediate(p2);
        }

        [Test]
        public void Phase1Draft_ConflictEdgeCases_ZeroValidDraw_OneValidWalkover_AndRound2FillsOpenSlots()
        {
            // Case A: 2 duplicate pairs -> 0 valid players -> Draw/Cancel Round 1
            var twoPairs = new[]
            {
                HeroClassType.Warrior, HeroClassType.Warrior,
                HeroClassType.Mage, HeroClassType.Mage
            };
            AIArena.StateMachine.DraftConflictResolver.ResolveRound1Draft(
                twoPairs, out bool[] elimA, out int activeA, out int walkoverA);

            Assert.AreEqual(0, activeA, "Two duplicate pairs must leave 0 valid heroes in Round 1.");
            Assert.AreEqual(-1, walkoverA);
            Assert.IsTrue(elimA[0] && elimA[1] && elimA[2] && elimA[3]);

            // Round 2 assigns all 4 open slots cleanly without duplicates
            var r2FromZero = AIArena.StateMachine.DraftConflictResolver.AssignRound2OpenSlots(twoPairs, elimA);
            Assert.AreEqual(4, new HashSet<HeroClassType>(r2FromZero).Count, "Round 2 must fill 4 distinct classes.");

            // Case B: 3 pick Warrior, 1 picks Paladin -> Paladin wins Round 1 by walkover (+7C), 3 eliminated (0C)
            var threeConflicts = new[]
            {
                HeroClassType.Warrior, HeroClassType.Warrior,
                HeroClassType.Warrior, HeroClassType.Paladin
            };
            AIArena.StateMachine.DraftConflictResolver.ResolveRound1Draft(
                threeConflicts, out bool[] elimB, out int activeB, out int walkoverB);

            Assert.AreEqual(1, activeB);
            Assert.AreEqual(3, walkoverB, "Sole non-conflicting player must win Round 1 by walkover.");
            Assert.IsTrue(elimB[0] && elimB[1] && elimB[2]);
            Assert.IsFalse(elimB[3]);

            // Verify Round 1 reward math for walkover vs eliminated
            var wallets = new[]
            {
                new CurrencyWallet(0), new CurrencyWallet(1), new CurrencyWallet(2), new CurrencyWallet(3)
            };
            for (int i = 0; i < 4; i++)
            {
                if (i == walkoverB) wallets[i].AddCoin(_economy.RoundWinnerCoinReward);
                else if (elimB[i]) wallets[i].AddCoin(_economy.Round1EliminatedCoinReward);
            }
            Assert.AreEqual(7, wallets[3].Coin);
            Assert.AreEqual(0, wallets[0].Coin);
            Assert.AreEqual(0, wallets[1].Coin);
            Assert.AreEqual(0, wallets[2].Coin);

            // Round 2 keeps Paladin for index 3 and fills Warrior/Mage/Archer for indices 0,1,2
            var r2FromOne = AIArena.StateMachine.DraftConflictResolver.AssignRound2OpenSlots(threeConflicts, elimB);
            Assert.AreEqual(HeroClassType.Paladin, r2FromOne[3]);
            Assert.AreEqual(4, new HashSet<HeroClassType>(r2FromOne).Count);
        }

        [Test]
        public void SaveSystem_DocumentsFolder_BackupSnapshot_And_MidSectionDataRoundtrip()
        {
            string dir = AIArena.Core.SaveSystem.SaveDirectory;
            Assert.IsTrue(dir.EndsWith("AIArenaIdle", StringComparison.OrdinalIgnoreCase),
                $"Expected Documents/AIArenaIdle path, got: {dir}");

            const string testFile = "_test_progress_roundtrip.json";
            var payload = new SectionProgressSaveData
            {
                HasActiveSection = true,
                SavedAtLocal = "29/11/2026 01:45:00",
                SectionNumber = 3,
                RoundNumber = 2,
                CurrentPhase = GamePhaseType.EquipAndTrade,
                PhaseRemainingSeconds = 185.5f,
                LegendaryPityPercent = 4.5f,
                RollsSinceLastLegendary = 7
            };
            payload.Heroes.Add(new HeroProgressSnapshot
            {
                AiId = 0,
                AssignedClass = HeroClassType.Paladin,
                RoundWins = 2,
                Coin = 17,
                EquippedWeaponId = "shield_rare_2",
                ReserveWeaponIds = new List<string> { "sword_epic_1" }
            });

            Assert.IsTrue(AIArena.Core.SaveSystem.Save(testFile, payload));
            var loaded = AIArena.Core.SaveSystem.LoadOrCreate<SectionProgressSaveData>(testFile);
            Assert.IsTrue(loaded.HasActiveSection);
            Assert.AreEqual(3, loaded.SectionNumber);
            Assert.AreEqual(2, loaded.RoundNumber);
            Assert.AreEqual(GamePhaseType.EquipAndTrade, loaded.CurrentPhase);
            Assert.AreEqual(4.5f, loaded.LegendaryPityPercent, 0.001f);
            Assert.AreEqual(1, loaded.Heroes.Count);
            Assert.AreEqual("shield_rare_2", loaded.Heroes[0].EquippedWeaponId);

            string backupPath = AIArena.Core.SaveSystem.CreateBackupSnapshot(testFile, "TestSnap");
            Assert.IsFalse(string.IsNullOrEmpty(backupPath));
            Assert.IsTrue(System.IO.File.Exists(backupPath));

            // Clean up test temp files
            AIArena.Core.SaveSystem.Delete(testFile);
            System.IO.File.Delete(backupPath);
        }

        [Test]
        public void ObjectPool_ProjectileSpawnAndDespawn_SetsPoolKeyAndDeactivatesCleanly()
        {
            var containerGo = new GameObject("_TestPoolContainer");
            var prefabGo = new GameObject("_TestProjectilePrefab");
            var projPrefab = prefabGo.AddComponent<AIArena.Pooling.PoolableProjectile>();

            // Test both direct IPoolable registration AND Transform registration fallback!
            var pool = new AIArena.Pooling.ObjectPool<Component>("Projectile_Arrow", projPrefab, containerGo.transform, 1);
            var spawnedComp = pool.Spawn(Vector3.zero, Quaternion.identity);
            var proj = spawnedComp.GetComponent<AIArena.Pooling.PoolableProjectile>();

            Assert.IsNotNull(proj);
            Assert.IsTrue(proj.gameObject.activeSelf);
            Assert.AreEqual("Projectile_Arrow", proj.PoolKey, "PoolKey must be assigned on spawn so Despawn never silently returns.");
            Assert.AreEqual(1, pool.ActiveCount);

            pool.Despawn(proj);
            Assert.IsFalse(proj.gameObject.activeSelf, "Projectile must deactivate cleanly on despawn instead of freezing at endpoint.");
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(1, pool.InactiveCount);

            UnityEngine.Object.DestroyImmediate(prefabGo);
            UnityEngine.Object.DestroyImmediate(containerGo);
        }

        [Test]
        public void WindowDragFilter_BlocksButtons_AllowsEmptyScene_And_SettingsDefaultsPersist()
        {
            var bgGo = new GameObject("_TestEmptySceneBg");
            var btnGo = new GameObject("_TestActionButton");
            btnGo.AddComponent<UnityEngine.UI.Button>();
            var childLbl = new GameObject("_TestButtonChildText");
            childLbl.transform.SetParent(btnGo.transform, false);

            Assert.IsFalse(AIArena.UI.SceneWindowDragger.IsInteractiveObject(bgGo),
                "Empty scene/panel background must allow click-anywhere window dragging.");
            Assert.IsTrue(AIArena.UI.SceneWindowDragger.IsInteractiveObject(btnGo),
                "Functional buttons must NEVER trigger window drag.");
            Assert.IsTrue(AIArena.UI.SceneWindowDragger.IsInteractiveObject(childLbl),
                "Child labels inside functional buttons must also block window drag.");

            var settings = new UserSettingsData();
            Assert.IsTrue(settings.AllowWindowDrag);
            settings.AllowWindowDrag = false;
            settings.AlwaysOnTop = true;
            string json = JsonUtility.ToJson(settings);
            var restored = JsonUtility.FromJson<UserSettingsData>(json);
            Assert.IsFalse(restored.AllowWindowDrag);
            Assert.IsTrue(restored.AlwaysOnTop);

            UnityEngine.Object.DestroyImmediate(btnGo);
            UnityEngine.Object.DestroyImmediate(bgGo);
        }

        [Test]
        public void WindowPresets_AreAllSquare_NoTaskbarStrip_AndLegacyMigrationWorks()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:WindowPresetsConfig");
            Assert.Greater(guids.Length, 0, "WindowPresetsConfig asset must exist.");
            var cfg = UnityEditor.AssetDatabase.LoadAssetAtPath<WindowPresetsConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            Assert.IsNotNull(cfg);
            Assert.GreaterOrEqual(cfg.Presets.Count, 6, "Must offer compact, standard, and multiple larger square window options.");

            int maxSquare = 0;
            foreach (var p in cfg.Presets)
            {
                Assert.AreEqual(p.Width, p.Height, $"Preset '{p.Name}' must be strictly square (Width == Height).");
                Assert.GreaterOrEqual(p.Width, 640, $"Preset '{p.Name}' must be >= 640px so PixelPerfectCamera stays >= 2x.");
                Assert.AreEqual(WindowLayoutMode.CornerBox, p.LayoutMode, $"Preset '{p.Name}' must not use deprecated TaskbarStrip.");
                Assert.IsFalse(p.Name.IndexOf("Taskbar", StringComparison.OrdinalIgnoreCase) >= 0, $"Preset '{p.Name}' must not mention Taskbar.");
                if (p.Width > maxSquare) maxSquare = p.Width;
            }
            Assert.GreaterOrEqual(maxSquare, 1200, "Must include larger square window presets up to at least 1200x1200.");

            // Legacy TaskbarStrip save must auto-migrate back to default square preset
            var legacy = new UserSettingsData
            {
                WindowPresetIndex = 7,
                CustomWidth = 1280,
                CustomHeight = 300,
                LayoutMode = WindowLayoutMode.TaskbarStrip,
                AnchorMode = WindowAnchorMode.BottomTaskbar,
                HasCustomWindowPos = true
            };
            Assert.IsTrue(legacy.NormalizeWindowSettings(cfg));
            Assert.AreEqual(WindowLayoutMode.CornerBox, legacy.LayoutMode);
            Assert.AreEqual(WindowAnchorMode.CenterFree, legacy.AnchorMode);
            Assert.AreEqual(legacy.CustomWidth, legacy.CustomHeight);
            Assert.AreEqual(cfg.Presets[cfg.DefaultPresetIndex].Width, legacy.CustomWidth);
            Assert.IsFalse(legacy.HasCustomWindowPos);

            // Work-area clamping must strictly preserve 1:1 square ratio on 1080p monitors!
            AIArena.Core.WindowManager.FitWindowSizeToWorkArea(1280, 1280, maxClientW: 1904, maxClientH: 1001, out int fitW, out int fitH);
            Assert.AreEqual(1001, fitW);
            Assert.AreEqual(1001, fitH);
        }

        [Test]
        public void AuditFixes_NoWrongClassShopBuy_FairTradeFloor_Phase2Reset_AndNoDiplomacySpam()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            Assert.Greater(guids.Length, 0);
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));

            // 1. AutoEquipBest & EstimatePowerScore: Common matched Shield must outscore Legendary wrong-class Bow!
            var commonShield = db.Weapons.Find(w => w.RequiredClass == HeroClassType.Paladin && w.Rarity == ItemRarity.Common);
            var legBow = db.Weapons.Find(w => w.RequiredClass == HeroClassType.Archer && w.Rarity == ItemRarity.Legendary);
            Assert.IsNotNull(commonShield);
            Assert.IsNotNull(legBow);
            Assert.Greater(commonShield.EstimatePowerScore(HeroClassType.Paladin), legBow.EstimatePowerScore(HeroClassType.Paladin),
                "Common matched-class weapon must outscore Legendary wrong-class weapon.");

            var pal = CreateUnit(0, "Bíp", db.GetClassConfig(HeroClassType.Paladin));
            pal.Inventory.AddWeapon(legBow, HeroClassType.Paladin);
            pal.Inventory.AddWeapon(commonShield, HeroClassType.Paladin);
            Assert.AreEqual(commonShield, pal.Inventory.EquippedWeapon, "Paladin must auto-equip matched Shield over Legendary Bow.");

            // 2. Private Shop: AI must NEVER buy a wrong-class weapon even with 40 Coin!
            pal.Wallet.AddCoin(40);
            var wrongOnlyPool = new List<WeaponConfig> { legBow };
            var dropSvc = new WeaponDropService(wrongOnlyPool, db.Economy);
            var shopSvc = new ShopService(db.Economy, dropSvc, db.Consumables);
            var offer = shopSvc.GenerateShopForAI(0, new System.Random(1));
            int coinBeforeShop = pal.Wallet.Coin;
            var agent0 = new AIAgent(db.Personalities[0], pal, new AiPersistentProfile { AiId = 0 }, new CpuUtilityEvaluator());
            agent0.PerformShopDecisions(shopSvc, new System.Random(2));
            Assert.IsFalse(offer.HasBoughtWeapon, "AI must never spend Coin on wrong-class weapons in Private Shop.");
            Assert.GreaterOrEqual(pal.Wallet.Coin, coinBeforeShop - 10, "AI should not waste 28C on wrong-class Legendary.");

            // 3. Trade floor: AI holding wrong-class Epic/Legendary must reject trading it for a Common junk item!
            var commonStaff = db.Weapons.Find(w => w.RequiredClass == HeroClassType.Mage && w.Rarity == ItemRarity.Common);
            var epicShield = db.Weapons.Find(w => w.RequiredClass == HeroClassType.Paladin && w.Rarity == ItemRarity.Epic);
            var arc = CreateUnit(3, "Keo", db.GetClassConfig(HeroClassType.Archer));
            var agent3 = new AIAgent(db.Personalities[3], arc, new AiPersistentProfile { AiId = 3 }, new CpuUtilityEvaluator());
            var badDeal = new TradeProposal
            {
                InitiatorAiId = 0,
                TargetAiId = 3,
                OfferedWeapon = commonStaff,
                RequestedWeapon = epicShield,
                CoinSweetenerFromInitiator = 2,
                ClaimedOfferedRarity = ItemRarity.Common,
                IsDeception = false
            };
            Assert.IsFalse(agent3.EvaluateIncomingTrade(badDeal, agent0, new System.Random(3), out _),
                "AI must reject trading away an Epic weapon for a Common weapon + 2C.");

            // 4. Phase 2 reset: restores full HP and clears stale Shield WITHOUT consuming pending consumables!
            pal.ApplyRawHpDamage(90);
            pal.IsShieldActive = true;
            pal.ShieldAbsorbedDamage = 112;
            pal.Inventory.ApplyConsumablePurchase(db.Consumables.Find(c => c.Type == ConsumableType.HealPotion));
            Assert.Greater(pal.Inventory.PendingBonusHp, 0);
            pal.RefreshReadyForPhase2();
            Assert.AreEqual(pal.MaxHp, pal.CurrentHp, "Phase 2 reset must restore full HP.");
            Assert.IsFalse(pal.IsShieldActive, "Phase 2 reset must clear stale previous-round Shield.");
            Assert.Greater(pal.Inventory.PendingBonusHp, 0, "Phase 2 reset must preserve pending consumables for Phase 3.");

            // 5. Diplomacy anti-spam: once target declines in a round, proposer cannot re-propose same pair until round ends!
            var mem = new AIMemoryStore(db.Personalities, false);
            var dip = new AIArena.Diplomacy.DiplomacyService(db.DiplomacyConfig, mem);
            dip.MarkRejectedThisRound(1, 3);
            Assert.IsTrue(dip.WasRejectedThisRound(1, 3));
            dip.OnRoundEnded();
            Assert.IsFalse(dip.WasRejectedThisRound(1, 3), "Rejection flag must clear cleanly when round ends.");
        }

        [Test]
        public void CombatSkillTelegraph_PredictsReactions_FormatsCooldownsAndStatuses()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            Assert.Greater(guids.Length, 0);
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));

            var war = CreateUnit(0, "Cọc", db.GetClassConfig(HeroClassType.Warrior));
            var mage = CreateUnit(1, "Mưu", db.GetClassConfig(HeroClassType.Mage));
            var pal = CreateUnit(2, "Bíp", db.GetClassConfig(HeroClassType.Paladin));
            var all = new List<HeroUnit> { war, mage, pal };

            // Overload prediction: Lightning on Burning target -> [QUÁ TẢI!]
            pal.Status.ApplyBurn(1, 10, 2);
            var boltCmd = new CombatActionCommand { ActorAiId = 1, ActionType = CombatActionType.MageCastLightning, TargetAiIds = new List<int> { 2 } };
            Assert.AreEqual("Thiên Lôi", CombatSkillDisplayFormatter.GetSkillShortName(boltCmd));
            Assert.AreEqual("[QUÁ TẢI!]", CombatSkillDisplayFormatter.PredictReactionTag(boltCmd, all));

            // Vaporize prediction: Water on Burning target -> [BỐC HƠI!]
            var waterCmd = new CombatActionCommand { ActorAiId = 1, ActionType = CombatActionType.MageCastWater, TargetAiIds = new List<int> { 2 } };
            Assert.AreEqual("[BỐC HƠI!]", CombatSkillDisplayFormatter.PredictReactionTag(waterCmd, all));

            // Shield Breaker on active Paladin Shield -> [PHÁ KHIÊN!]
            pal.PaladinState.Activate(3);
            var sbCmd = new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.WarriorShieldBreaker, TargetAiIds = new List<int> { 2 } };
            Assert.AreEqual("Phá Giáp", CombatSkillDisplayFormatter.GetSkillShortName(sbCmd));
            Assert.AreEqual("[PHÁ KHIÊN!]", CombatSkillDisplayFormatter.PredictReactionTag(sbCmd, all));

            // Compact 1-line strip includes cooldowns + debuffs cleanly
            war.WarriorShieldBreakerCooldown = 2;
            war.Status.ApplyMarked(0.18f, 2);
            string warStrip = CombatSkillDisplayFormatter.FormatCompactSkillAndStatusStrip(war);
            StringAssert.Contains("Phá Giáp", warStrip);
            StringAssert.Contains("2L", warStrip);
            StringAssert.Contains("[Đánh Dấu]", warStrip);

            mage.MageState.BeginChannel(new List<MageElement> { MageElement.Fire, MageElement.Lightning }, 2);
            string mageStrip = CombatSkillDisplayFormatter.FormatCompactSkillAndStatusStrip(mage);
            StringAssert.Contains("Tích: Lửa+Sét", mageStrip);
        }

        [Test]
        public void EpisodicMemory_AndOpponentLearning_EnforceCapsAndAdaptDraftAffinity()
        {
            var p0 = ScriptableObject.CreateInstance<AIPersonalityConfig>();
            p0.AiId = 0; p0.DisplayName = "Bíp";
            p0.PreferredClasses = new[] { HeroClassType.Warrior, HeroClassType.Archer };
            var store = new AIMemoryStore(new[] { p0 }, loadFromDisk: false);

            // Push 30 memories & 8 thoughts -> verify strict O(1) caps for infinite 24/7 play
            for (int i = 0; i < 30; i++)
            {
                store.RecordTradeEpisode(0, 2, "Mưu", $"Kiếm #{i}", wasDeceived: true, caughtBluff: false, fairSwap: false, iDeceivedOther: false, sectionNumber: i + 1);
            }
            for (int i = 0; i < 8; i++)
            {
                store.RecordInnerThought(0, $"Suy nghĩ #{i}");
            }

            var prof = store.GetProfile(0);
            Assert.AreEqual(AiPersistentProfile.MaxEpisodicMemories, prof.EpisodicMemories.Count, "Episodic memory must cap at 24 entries.");
            Assert.AreEqual(AiPersistentProfile.MaxRecentThoughts, prof.RecentThoughts.Count, "Recent thoughts must cap at 5 entries.");
            Assert.Greater(prof.SelfAwareness, 0.4f, "Self-awareness must grow through lived experiences.");

            // Record real win-rate experience: 6 wins on Mage vs 0/6 on Warrior
            for (int r = 0; r < 6; r++)
            {
                store.RecordClassRoundExperience(0, HeroClassType.Mage, won: true);
                store.RecordClassRoundExperience(0, HeroClassType.Warrior, won: false);
            }

            var hero = new HeroUnit(0, "Bíp", new CurrencyWallet(0), new HeroInventory(0, 4));
            var agent = new AIAgent(p0, hero, prof, new CpuUtilityEvaluator());
            Assert.Greater(agent.EvaluateClassAffinity(HeroClassType.Mage), agent.EvaluateClassAffinity(HeroClassType.Warrior),
                "100% win rate on Mage vs 0% win rate on Warrior must actually shift AI preference toward Mage.");

            // Record rival stubbornness
            store.RecordDraftConflict(0, 1, "Cọc", HeroClassType.Warrior, rivalRefused: true, iYielded: true, sectionNumber: 2);
            Assert.GreaterOrEqual(prof.GetOrCreateOpponent(1).DraftStubbornness, 0.99f);

            UnityEngine.Object.DestroyImmediate(p0);
        }

        [Test]
        public void DualChannelPromptAndParser_SeparatesThought_Spoken_Silence_AndJsonFields()
        {
            string rawSpoken = "NGHI: Tại sao lúc nãy mình lại nhường hắn nhỉ?\nNOI: Được thôi, tôi đổi sang Pháp Sư.";
            var parsedSpoken = AIArena.Chat.AIMindPromptHelper.ParseDualChannelResponse(rawSpoken, allowSilence: true, thoughtOnly: false);
            Assert.AreEqual("Tại sao lúc nãy mình lại nhường hắn nhỉ?", parsedSpoken.InnerThought);
            Assert.AreEqual("Được thôi, tôi đổi sang Pháp Sư.", parsedSpoken.SpokenLine);
            Assert.IsFalse(parsedSpoken.ChoseSilence);

            string rawSilent = "NGHĨ: Nói ra lúc này chỉ tổ làm hắn đề phòng.\nNÓI: IM_LANG";
            var parsedSilent = AIArena.Chat.AIMindPromptHelper.ParseDualChannelResponse(rawSilent, allowSilence: true, thoughtOnly: false);
            Assert.AreEqual("Nói ra lúc này chỉ tổ làm hắn đề phòng.", parsedSilent.InnerThought);
            Assert.IsTrue(parsedSilent.ChoseSilence, "IM_LANG must result in pure silence without emitting '...' spam.");
            Assert.AreEqual(string.Empty, parsedSilent.SpokenLine);

            // Verify zero-dependency JSON extraction across Ollama, OpenAI, and Gemini formats
            Assert.AreEqual("Chào bạn", AIArena.Chat.AIMindPromptHelper.ExtractJsonStringField("{\"response\":\"Chào bạn\"}", "response"));
            Assert.AreEqual("Sẵn sàng\nOK", AIArena.Chat.AIMindPromptHelper.ExtractJsonStringField("{\"choices\":[{\"message\":{\"content\":\"Sẵn sàng\\nOK\"}}]}", "content"));
            Assert.AreEqual("Tỉnh thức", AIArena.Chat.AIMindPromptHelper.ExtractJsonStringField("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Tỉnh thức\"}]}}]}", "text"));
        }

        [Test]
        public void ExternalApiProvider_SanitizesSecretKey_AndEnforcesCooldown()
        {
            const string fakeSecret = "AIzaSySecretKey123456";
            string sanitized = AIArena.Chat.ExternalApiKeyDialogueProvider.SanitizeError(
                $"HTTP 403 failed with key {fakeSecret} on endpoint", fakeSecret);
            Assert.IsFalse(sanitized.Contains(fakeSecret), "API Key must NEVER appear in logs or sanitized errors.");
            Assert.IsTrue(sanitized.Contains("***"));

            var offline = new AIArena.Chat.ProceduralVietnameseDialogueProvider(null);
            var ext = new AIArena.Chat.ExternalApiKeyDialogueProvider(offline);
            ext.Configure(ExternalApiPreset.GoogleGemini, "", "", fakeSecret, 8f, 0.8f, minIntervalSeconds: 6f, fallbackOnError: true);

            var t0 = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            Assert.IsFalse(ext.IsWithinRateLimitCooldown(t0));
            ext.MarkExternalCall(t0);
            Assert.IsTrue(ext.IsWithinRateLimitCooldown(t0.AddSeconds(3)), "Calls inside cooldown must be throttled.");
            Assert.IsFalse(ext.IsWithinRateLimitCooldown(t0.AddSeconds(7)), "Calls after cooldown must be permitted.");

            // Verify Gemini thinking-part filter returns final non-thought reply
            const string geminiJson = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"internal reasoning\",\"thought\":true},{\"text\":\"Sẵn sàng.\"}]}}]}";
            Assert.AreEqual("Sẵn sàng.", AIArena.Chat.ExternalApiKeyDialogueProvider.ExtractGeminiResponseText(geminiJson));

            // Verify retired Gemini 2.5 Flash-Lite auto-migrates to active dynamic alias
            var legacy = new UserSettingsData { ExternalPreset = ExternalApiPreset.GoogleGemini, ExternalApiModel = "gemini-2.5-flash-lite" };
            legacy.NormalizeLegacyAiFields();
            Assert.AreEqual("gemini-flash-lite-latest", legacy.ExternalApiModel);
        }

        [Test]
        public void ChatManager_HotSwapModes_PreservesAllMessages_AndEnforcesRollingCap()
        {
            var go = new GameObject("_TestChatManager");
            var mgr = go.AddComponent<AIArena.Chat.ChatManager>();
            mgr.Initialize(null, null, DialogueBackendMode.OfflineVietnamese);

            mgr.PostRawMessage(AIArena.Chat.ChatManager.PublicChannelId, 0, "Bíp", Color.cyan, "Chào cả phòng.");
            mgr.PostInnerThoughtDirect(0, "Bíp", Color.cyan, "Tại sao mình lại ở đây?");

            int epoch0 = mgr.ProviderEpoch;
            var settings = new UserSettingsData { DialogueBackend = DialogueBackendMode.LocalModel, LocalModelName = "qwen2.5:3b" };
            mgr.ApplyAiSettings(settings);
            Assert.Greater(mgr.ProviderEpoch, epoch0);
            Assert.AreEqual(DialogueBackendMode.LocalModel, mgr.ActiveBackendMode);

            settings.DialogueBackend = DialogueBackendMode.ExternalApiKey;
            mgr.ApplyAiSettings(settings);
            Assert.AreEqual(DialogueBackendMode.ExternalApiKey, mgr.ActiveBackendMode);

            settings.DialogueBackend = DialogueBackendMode.OfflineVietnamese;
            mgr.ApplyAiSettings(settings);
            Assert.AreEqual(DialogueBackendMode.OfflineVietnamese, mgr.ActiveBackendMode);

            // Zero messages lost across hot-swaps, and thoughts stay strictly isolated from Public!
            var pub = mgr.GetChannel(AIArena.Chat.ChatManager.PublicChannelId);
            var thoughts = mgr.GetChannel(AIArena.Chat.ChatManager.InnerThoughtChannelId);
            Assert.AreEqual(1, pub.Messages.Count);
            Assert.AreEqual(1, thoughts.Messages.Count);
            Assert.AreEqual("Chào cả phòng.", pub.Messages[0].Text);
            Assert.AreEqual("Tại sao mình lại ở đây?", thoughts.Messages[0].Text);

            // Verify 120-message rolling cap for infinite 24/7 runs
            for (int i = 0; i < 150; i++)
            {
                mgr.PostRawMessage(AIArena.Chat.ChatManager.PublicChannelId, 1, "Cọc", Color.red, $"Line {i}");
            }
            Assert.AreEqual(AIArena.Chat.ChatManager.MaxMessagesPerChannel, pub.Messages.Count, "Channel must strictly cap at 120 messages.");

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void MainArenaScene_ModalsAreDeadCentered_AndStagesAreSymmetric()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                "Assets/_Project/Scenes/MainArena.unity",
                UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                Canvas canvas = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    canvas = root.GetComponentInChildren<Canvas>(true);
                    if (canvas != null) break;
                }
                Assert.IsNotNull(canvas, "MainArena scene must contain MainCanvas.");

                var modalLayer = canvas.transform.Find("ModalOverlayLayer") as RectTransform;
                Assert.IsNotNull(modalLayer, "ModalOverlayLayer must exist below TopBar.");
                Assert.AreEqual(0.942f, modalLayer.anchorMax.y, 0.002f);

                string[] centeredCards =
                {
                    "ModalOverlayLayer/SettingsModal/SettingsCard",
                    "ModalOverlayLayer/SettingsModal/HelpPopoverOverlay/HelpCard",
                    "ModalOverlayLayer/AIInspectorModal/InspectorCard"
                };
                foreach (string path in centeredCards)
                {
                    var rt = canvas.transform.Find(path) as RectTransform;
                    Assert.IsNotNull(rt, $"Missing centered modal card: {path}");
                    Assert.AreEqual(0.5f, rt.anchorMin.x, 0.001f, path);
                    Assert.AreEqual(0.5f, rt.anchorMin.y, 0.001f, path);
                    Assert.AreEqual(0.5f, rt.anchorMax.x, 0.001f, path);
                    Assert.AreEqual(0.5f, rt.anchorMax.y, 0.001f, path);
                    Assert.AreEqual(0f, rt.anchoredPosition.x, 0.01f, path);
                    Assert.AreEqual(0f, rt.anchoredPosition.y, 0.01f, path);
                }

                string[] stages =
                {
                    "ArenaViewportRegion/Stage_Phase1Draft",
                    "ArenaViewportRegion/Stage_Phase2Market",
                    "ArenaViewportRegion/Stage_Phase4Victory"
                };
                foreach (string path in stages)
                {
                    var rt = canvas.transform.Find(path) as RectTransform;
                    Assert.IsNotNull(rt, $"Missing stage: {path}");
                    Assert.AreEqual(rt.anchorMin.y, 1f - rt.anchorMax.y, 0.002f, $"Vertical margins must be symmetric on {path}");
                    Assert.AreEqual(rt.anchorMin.x, 1f - rt.anchorMax.x, 0.002f, $"Horizontal margins must be symmetric on {path}");
                }

                // Verify ExternalChatPopupServer has been completely removed from the runtime assembly!
                Assert.IsNull(System.Type.GetType("AIArena.Chat.ExternalChatPopupServer, AIArena.Runtime"),
                    "ExternalChatPopupServer must be removed from runtime codebase.");

                var leftChat = canvas.transform.Find("LeftChatDockHost/LeftChatPanel") as RectTransform;
                Assert.IsNotNull(leftChat, "LeftChatPanel must exist docked on left of canvas.");
                Assert.AreEqual(0f, leftChat.anchorMin.x, 0.001f);
                Assert.AreEqual(0f, leftChat.anchorMax.x, 0.001f);
                Assert.AreEqual(0.942f, leftChat.anchorMax.y, 0.002f);
                Assert.IsNull(leftChat.Find("ChatTitleBar/PopoutChatBtn"), "Browser popout button must be removed.");

                var splitter = leftChat.Find("RightEdgeResizeSplitter");
                Assert.IsNotNull(splitter, "RightEdgeResizeSplitter must exist on LeftChatPanel.");
                Assert.IsNotNull(splitter.GetComponent<AIArena.UI.FloatingWindowResizeHandle>(), "Splitter must have FloatingWindowResizeHandle.");

                var dockCtrl = leftChat.GetComponent<AIArena.UI.FloatingWindowController>();
                Assert.IsNotNull(dockCtrl);
                dockCtrl.SetDockedWidth(310f);
                Assert.AreEqual(310f, dockCtrl.CurrentDockedWidth, 0.5f, "LeftChatPanel width must resize smoothly.");

                Assert.IsNotNull(canvas.transform.Find("ModalOverlayLayer/SettingsModal/SettingsCard/Footer/QuitGameBtn"),
                    "Settings footer must contain QuitGameBtn.");
                Assert.IsTrue(UnityEditor.PlayerSettings.resizableWindow,
                    "PlayerSettings.resizableWindow must be true so Windows Maximize never stretches or breaks UI hitboxes.");
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TriTierMemory_CoreMilestonesSurvive100Events_AndRetrieverRecallsSection2AtSection500()
        {
            var p0 = ScriptableObject.CreateInstance<AIPersonalityConfig>();
            p0.AiId = 0; p0.DisplayName = "Bíp";
            var store = new AIMemoryStore(new[] { p0 }, loadFromDisk: false);

            // Founding Section 2 betrayal by Mưu over Kiếm Lửa
            store.RecordTradeEpisode(0, 2, "Mưu", "Kiếm Lửa", wasDeceived: true, caughtBluff: false, fairSwap: false, iDeceivedOther: false, sectionNumber: 2);

            // Push 100 newer unrelated minor events across Sections 3..102 -> pushes Section 2 out of 24-slot short-term buffer!
            for (int sec = 3; sec <= 102; sec++)
            {
                store.RecordTradeEpisode(0, 3, "Keo", $"Cung Gỗ #{sec}", wasDeceived: false, caughtBluff: false, fairSwap: true, iDeceivedOther: false, sectionNumber: sec);
            }

            var prof = store.GetProfile(0);
            Assert.AreEqual(AiPersistentProfile.MaxEpisodicMemories, prof.EpisodicMemories.Count);
            Assert.IsFalse(prof.EpisodicMemories.Exists(m => m.SectionNumber == 2), "Section 2 should age out of short-term 24-slot memory.");
            Assert.IsTrue(prof.CoreMilestones.Exists(m => m.SectionNumber == 2 && m.OtherName == "Mưu"),
                "Founding betrayal from Section 2 must stay immortal in CoreMilestones!");

            // Add an EraSummary and verify Tier 3 LocalMemoryRetriever recalls Section 2 when facing Mưu at Section 500!
            prof.AddEraSummary("Chặng Vòng 1–10: Hay bị Mưu lừa, dần chuyển sang Pháp Sư.");
            string[] retrieved = LocalMemoryRetriever.RetrieveRelevantMemories(
                prof, chronicle: null, currentSection: 500, targetAiId: 2, targetName: "Mưu", subjectName: "Kiếm Lửa", maxResults: 4);

            Assert.AreEqual(4, retrieved.Length, "Retriever must return strictly bounded 4-line constant context.");
            Assert.IsTrue(Array.Exists(retrieved, s => s.Contains("Vòng 2") && s.Contains("Mưu") && s.Contains("Kiếm Lửa")),
                "At Section 500 facing Mưu, Tier 3 Retriever must pull back the immortal Section 2 memory!");
            Assert.IsTrue(Array.Exists(retrieved, s => s.Contains("Chặng Vòng 1–10")),
                "Retriever must include long-arc EraSummary.");

            UnityEngine.Object.DestroyImmediate(p0);
        }

        [Test]
        public void ChronicleStore_AppendFlush_RestoresTailWithDivider_AndMigratesDirectorySafely()
        {
            string tempA = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AIArenaTest_A_" + Guid.NewGuid().ToString("N"));
            string tempB = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AIArenaTest_B_" + Guid.NewGuid().ToString("N"));
            try
            {
                AIArena.Core.SaveSystem.SetTestDirectoryOverride(tempA);
                var chronicle = new AIChronicleStore(loadExisting: false);

                for (int i = 0; i < 50; i++)
                {
                    chronicle.Append(new ChronicleRecord
                    {
                        Section = 1, Round = 1, AiId = 0, SenderName = "Bíp", SenderColorHex = "#34D399",
                        Kind = ChronicleEntryKind.Spoken, ChannelId = "public", Text = $"Lời nói #{i}"
                    });
                    chronicle.Append(new ChronicleRecord
                    {
                        Section = 1, Round = 1, AiId = 2, SenderName = "Mưu", SenderColorHex = "#A78BFA",
                        Kind = ChronicleEntryKind.Thought, ChannelId = "thoughts", EmotionalWeight = 0.45f, Text = $"Nội tâm #{i}"
                    });
                }
                chronicle.Flush();

                // Reload into fresh ChronicleStore and restore last 40 lines into ChatManager!
                var reloaded = new AIChronicleStore(loadExisting: true);
                Assert.AreEqual(100, reloaded.TotalLineCount);

                var go = new GameObject("_TestChatRestore");
                var chat = go.AddComponent<AIArena.Chat.ChatManager>();
                chat.Initialize(null, null, DialogueBackendMode.OfflineVietnamese);
                chat.AttachChronicle(reloaded);
                int count = chat.RestoreRecentHistoryFromChronicle(40);

                Assert.AreEqual(80, count, "Should restore 40 Public + 40 InnerThought entries.");
                var pubMsgs = chat.GetChannel(AIArena.Chat.ChatManager.PublicChannelId).Messages;
                Assert.AreEqual("— Phiên trước —", pubMsgs[pubMsgs.Count - 1].Text);
                Assert.AreEqual("Lời nói #49", pubMsgs[pubMsgs.Count - 2].Text);

                // Verify storage migration copies chronicle & save files cleanly to tempB
                AIArena.Core.SaveSystem.Save("dummy_mem.json", new UserSettingsData());
                bool ok = AIArena.Core.SaveSystem.MigrateStorageLocation(SaveStorageLocation.CustomDirectory, tempB, out string msg);
                Assert.IsTrue(ok, msg);
                Assert.IsTrue(System.IO.File.Exists(System.IO.Path.Combine(tempB, AIChronicleStore.ActiveFileName)));
                Assert.IsTrue(System.IO.File.Exists(System.IO.Path.Combine(tempB, "dummy_mem.json")));

                UnityEngine.Object.DestroyImmediate(go);
            }
            finally
            {
                AIArena.Core.SaveSystem.SetTestDirectoryOverride(null);
                if (System.IO.Directory.Exists(tempA)) System.IO.Directory.Delete(tempA, true);
                if (System.IO.Directory.Exists(tempB)) System.IO.Directory.Delete(tempB, true);
            }
        }

        [Test]
        public void Mage_TargetedHeal_1TurnCooldown_AndMultiCastCappedAtTwoSkillsByMana()
        {
            var mageCfg = ScriptableObject.CreateInstance<HeroClassConfig>();
            mageCfg.ClassType = HeroClassType.Mage;
            mageCfg.MaxHp = 112; mageCfg.BaseAttack = 15; mageCfg.BaseDefense = 5;
            mageCfg.MaxMana = 80; mageCfg.ManaRegenPerTurn = 24; mageCfg.BasicAttackManaGain = 18;
            mageCfg.FireManaCost = 35; mageCfg.FireCooldown = 1;
            mageCfg.WaterManaCost = 30; mageCfg.WaterCooldown = 1;
            mageCfg.LightningManaCost = 40; mageCfg.LightningCooldown = 1;
            mageCfg.MageHealManaCost = 35; mageCfg.MageHealCooldown = 1; mageCfg.MageHealAmount = 28;
            mageCfg.MageMaxSkillsPerTurn = 2;

            var allyCfg = CreateClass(HeroClassType.Warrior, hp: 140, atk: 16, def: 8);
            var mage = CreateUnit(0, "Mage", mageCfg);
            var other = CreateUnit(1, "Other", allyCfg);
            var all = new List<HeroUnit> { mage, other };
            var rng = new System.Random(11);

            // Damage other hero first so Mage can heal them!
            other.ApplyRawHpDamage(50);
            int otherHpBeforeHeal = other.CurrentHp;

            // Start of turn 1: full 80 MP
            mage.Behavior.OnTurnStart(mage, all, _resolver, rng);
            var avail1 = mage.Behavior.GetAvailableActions(mage, new List<HeroUnit> { other });
            Assert.IsTrue(avail1.Exists(a => a.ActionType == CombatActionType.MageHealTarget && a.TargetAiIds.Contains(1)),
                "Mage must be able to target another alive hero with Heal.");
            Assert.IsTrue(avail1.Exists(a => a.ActionType == CombatActionType.MageHealTarget && a.TargetAiIds.Contains(0)),
                "Mage must be able to self-heal.");

            // Skill 1: Mage heals other hero (35 MP -> 45 MP left)
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.MageHealTarget,
                TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);

            int expectedHeal = Mathf.RoundToInt(mageCfg.MageHealAmount + other.MaxHp * mageCfg.MageHealMaxHpPercent);
            Assert.AreEqual(otherHpBeforeHeal + expectedHeal, other.CurrentHp, "MageHealTarget must heal chosen target using MaxHP-scaled formula.");
            Assert.AreEqual(45, mage.CurrentMana);
            Assert.AreEqual(1, mage.MageHealCooldown);
            Assert.IsTrue(MageBehavior.CanCastFollowUpSkill(mage), "Mage with 45 MP after 1st skill can cast a 2nd skill.");

            // Follow-up list must NOT repeat MageHealTarget or include BasicAttack
            var avail2 = mage.Behavior.GetAvailableActions(mage, new List<HeroUnit> { other });
            Assert.IsFalse(avail2.Exists(a => a.ActionType == CombatActionType.MageHealTarget));
            Assert.IsFalse(avail2.Exists(a => a.ActionType == CombatActionType.BasicAttack));
            Assert.IsTrue(avail2.Exists(a => a.ActionType == CombatActionType.MageCastLightning));

            // Skill 2: Mage casts Lightning (40 MP -> 5 MP left)
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.MageCastLightning,
                TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);

            Assert.AreEqual(5, mage.CurrentMana);
            Assert.AreEqual(2, mage.MageState.SkillsCastThisTurn);
            Assert.IsFalse(MageBehavior.CanCastFollowUpSkill(mage), "Mage must be capped at max 2 skills/turn.");

            // Even if mana were magically topped up, hard cap blocks a 3rd skill in the same turn!
            mage.AddMana(80);
            Assert.IsFalse(MageBehavior.CanCastFollowUpSkill(mage), "Hard cap must prevent 3rd skill in same turn.");
            Assert.AreEqual(0, mage.Behavior.GetAvailableActions(mage, new List<HeroUnit> { other }).Count);

            // Next turn start: 1-turn cooldowns tick down to 0 and per-turn skill counter resets!
            mage.Behavior.OnTurnStart(mage, all, _resolver, rng);
            Assert.AreEqual(0, mage.MageHealCooldown);
            Assert.AreEqual(0, mage.LightningCooldown);
            Assert.AreEqual(0, mage.MageState.SkillsCastThisTurn);

            UnityEngine.Object.DestroyImmediate(mageCfg);
            UnityEngine.Object.DestroyImmediate(allyCfg);
        }

        [Test]
        public void BlockCharm_NegatesFirstIncomingHitCompletely_ThenSecondHitLands()
        {
            var mageCfg = CreateClass(HeroClassType.Mage, hp: 112, atk: 15, def: 5, maxMana: 80);
            var warCfg = CreateClass(HeroClassType.Warrior, hp: 136, atk: 20, def: 8);
            var blockItem = ScriptableObject.CreateInstance<ConsumableConfig>();
            blockItem.Type = ConsumableType.NextRoundBlockFirstHit;
            blockItem.Price = 6;
            blockItem.EffectValue = 1f;

            var mage = CreateUnit(0, "Mage", mageCfg);
            var war = CreateUnit(1, "War", warCfg);
            mage.Inventory.ApplyConsumablePurchase(blockItem);
            mage.PrepareForRound();

            Assert.AreEqual(1, mage.FirstHitBlockCharges, "Block charm must grant 1 first-hit block charge.");
            int hpBefore = mage.CurrentHp;

            // 1st incoming attack -> completely negated!
            int dmg1 = _resolver.DealDamage(war, mage, 35f, new System.Random(5));
            Assert.AreEqual(0, dmg1, "1st incoming hit must deal 0 damage.");
            Assert.AreEqual(hpBefore, mage.CurrentHp);
            Assert.AreEqual(0, mage.FirstHitBlockCharges, "Block charge must be consumed after blocking 1st hit.");

            // 2nd incoming attack -> lands normally!
            int dmg2 = _resolver.DealDamage(war, mage, 35f, new System.Random(5));
            Assert.Greater(dmg2, 0, "2nd incoming hit must deal normal damage.");
            Assert.AreEqual(hpBefore - dmg2, mage.CurrentHp);

            UnityEngine.Object.DestroyImmediate(mageCfg);
            UnityEngine.Object.DestroyImmediate(warCfg);
            UnityEngine.Object.DestroyImmediate(blockItem);
        }

        [Test]
        public void DirectWeaponSell_AndEcoCoinPouch_GrantsCorrectCoinAndNextRoundPayout()
        {
            var wallet = new CurrencyWallet(0);
            wallet.ResetSectionCoin(10);
            var inv = new HeroInventory(0, 4);

            var rareW = ScriptableObject.CreateInstance<WeaponConfig>();
            rareW.DisplayName = "Cung Lam"; rareW.Rarity = ItemRarity.Rare;
            var epicW = ScriptableObject.CreateInstance<WeaponConfig>();
            epicW.DisplayName = "Kiếm Tím"; epicW.Rarity = ItemRarity.Epic;

            var ecoItem = ScriptableObject.CreateInstance<ConsumableConfig>();
            ecoItem.DisplayName = "Túi Đầu Tư";
            ecoItem.Type = ConsumableType.EcoCoinBonus;
            ecoItem.Price = 4;
            ecoItem.EffectValue = 7f;

            var dropSvc = new WeaponDropService(new List<WeaponConfig> { rareW, epicW }, _economy);
            var shopSvc = new ShopService(_economy, dropSvc, new List<ConsumableConfig> { ecoItem });

            // Direct sell of dropped weapon grants exact rarity Coin without entering inventory!
            int gainedRare = shopSvc.SellDirectDropWeapon(0, rareW, wallet);
            Assert.AreEqual(_economy.RareWeaponSellPrice, gainedRare);
            Assert.AreEqual(10 + gainedRare, wallet.Coin);
            Assert.IsNull(inv.EquippedWeapon, "Directly sold drop must not enter inventory.");

            // Buy Eco Coin Pouch (-4C now -> +7C payout at next round's shop!)
            shopSvc.GenerateShopForAI(0, new System.Random(3));
            int beforeBuy = wallet.Coin;
            Assert.IsTrue(shopSvc.TryBuyConsumable(0, 0, wallet, inv));
            Assert.AreEqual(beforeBuy - 4, wallet.Coin);
            Assert.AreEqual(7, inv.PendingEcoCoinPayout);

            int payout = inv.ConsumePendingEcoCoinPayout();
            Assert.AreEqual(7, payout);
            Assert.AreEqual(0, inv.PendingEcoCoinPayout);
            wallet.AddCoin(payout);
            Assert.AreEqual(beforeBuy + 3, wallet.Coin, "Eco Coin Pouch must yield +3 net Coin next round.");

            UnityEngine.Object.DestroyImmediate(rareW);
            UnityEngine.Object.DestroyImmediate(epicW);
            UnityEngine.Object.DestroyImmediate(ecoItem);
        }

        [Test]
        public void PrivateShop_GeneratesFiveRandomWeaponsAndFourDefaultConsumables()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            Assert.Greater(guids.Length, 0, "GameDatabaseConfig asset must exist.");
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));

            var dropSvc = new WeaponDropService(db.Weapons, db.Economy);
            var shopSvc = new ShopService(db.Economy, dropSvc, db.Consumables);
            var offer = shopSvc.GenerateShopForAI(0, new System.Random(99));

            Assert.AreEqual(5, offer.Weapons.Count, "Private shop must display 5 random weapons.");
            Assert.AreEqual(4, offer.Consumables.Count, "Private shop must display all 4 default items.");
            Assert.IsTrue(offer.Consumables.Exists(c => c.Type == ConsumableType.HealPotion));
            Assert.IsTrue(offer.Consumables.Exists(c => c.Type == ConsumableType.NextRoundDamageBuff));
            Assert.IsTrue(offer.Consumables.Exists(c => c.Type == ConsumableType.NextRoundBlockFirstHit));
            Assert.IsTrue(offer.Consumables.Exists(c => c.Type == ConsumableType.EcoCoinBonus));

            var wallet = new CurrencyWallet(0);
            wallet.ResetSectionCoin(50);
            var inv = new HeroInventory(0, 4);
            Assert.IsTrue(shopSvc.TryBuyWeapon(0, 2, HeroClassType.Mage, wallet, inv));
            Assert.AreEqual(2, offer.PurchasedWeaponIndex);
            Assert.IsTrue(shopSvc.TryBuyConsumable(0, 3, wallet, inv));
            Assert.AreEqual(3, offer.PurchasedConsumableIndex);
        }

        [Test]
        public void FourClassBalance_SimulatedRounds_NoClassDominatesCompletely()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            var simRules = db.Rules;
            var simResolver = new CombatResolver(simRules);
            var evaluator = new CpuUtilityEvaluator();
            var rng = new System.Random(2026);

            var classes = new[] { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            var wins = new Dictionary<HeroClassType, int>
            {
                [HeroClassType.Warrior] = 0,
                [HeroClassType.Mage] = 0,
                [HeroClassType.Archer] = 0,
                [HeroClassType.Paladin] = 0
            };

            const int totalRounds = 120;
            for (int r = 0; r < totalRounds; r++)
            {
                var agents = new List<AIAgent>(4);
                var heroes = new List<HeroUnit>(4);
                for (int i = 0; i < 4; i++)
                {
                    var p = db.Personalities[i];
                    var cls = classes[(i + r) % 4]; // Rotate personalities across classes!
                    var hero = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                    HeroFactory.ConfigureHeroClass(hero, db.GetClassConfig(cls));
                    hero.PrepareForRound();
                    heroes.Add(hero);
                    agents.Add(new AIAgent(p, hero, new AiPersistentProfile { AiId = i }, evaluator));
                }

                int[] order = TurnOrderRoller.RollTurnOrder(heroes, rng, out _);
                int idx = 0;
                int turns = 0;
                while (turns++ < 60)
                {
                    int alive = 0; HeroUnit last = null;
                    for (int k = 0; k < 4; k++) if (heroes[k].IsAlive) { alive++; last = heroes[k]; }
                    if (alive <= 1)
                    {
                        if (last != null) wins[last.ClassType]++;
                        break;
                    }

                    HeroUnit actor = heroes[order[idx++ % order.Length]];
                    if (!actor.IsAlive) continue;
                    AIAgent ag = agents[actor.AiId];

                    simResolver.TickStartOfTurnStatus(actor, heroes);
                    if (!actor.IsAlive) continue;
                    bool consumed = actor.Behavior.OnTurnStart(actor, heroes, simResolver, rng);
                    if (consumed) continue;

                    var cmd = ag.ChooseCombatAction(heroes, rng);
                    if (cmd != null) actor.Behavior.ExecuteAction(actor, cmd, heroes, simResolver, rng);

                    // Execute Mage multi-cast follow-up just like live Phase3CombatState!
                    if (actor.ClassType == HeroClassType.Mage && actor.IsAlive && MageBehavior.CanCastFollowUpSkill(actor))
                    {
                        var follow = ag.ChooseFollowUpCombatAction(heroes, rng);
                        if (follow != null) actor.Behavior.ExecuteAction(actor, follow, heroes, simResolver, rng);
                    }
                }
            }

            Debug.Log($"[Balance 120-Round FFA] Warrior={wins[HeroClassType.Warrior]} ({wins[HeroClassType.Warrior] * 100f / totalRounds:0.0}%), " +
                      $"Mage={wins[HeroClassType.Mage]} ({wins[HeroClassType.Mage] * 100f / totalRounds:0.0}%), " +
                      $"Archer={wins[HeroClassType.Archer]} ({wins[HeroClassType.Archer] * 100f / totalRounds:0.0}%), " +
                      $"Paladin={wins[HeroClassType.Paladin]} ({wins[HeroClassType.Paladin] * 100f / totalRounds:0.0}%)");

            foreach (var kv in wins)
            {
                float rate = kv.Value / (float)totalRounds;
                Assert.GreaterOrEqual(rate, 0.12f, $"{kv.Key} is too weak ({rate:P1} win rate in 120-round FFA).");
                Assert.LessOrEqual(rate, 0.42f, $"{kv.Key} is too dominant ({rate:P1} win rate in 120-round FFA).");
            }
        }

        [Test]
        public void DialogueBank_NeverLeaksCrossPersonality_AndHasNoEnglishOrSilenceSpam()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:DialogueBankSO");
            Assert.Greater(guids.Length, 0, "DialogueBank_VN asset must exist.");
            var bank = UnityEditor.AssetDatabase.LoadAssetAtPath<DialogueBankSO>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            Assert.IsNotNull(bank);

            AIPersonalityType[] personalities =
            {
                AIPersonalityType.CheerfulSocial,
                AIPersonalityType.HotHeadedImpulsive,
                AIPersonalityType.ConfidentSchemer,
                AIPersonalityType.GreedyStubborn
            };
            ChatIntentType[] coreIntents =
            {
                ChatIntentType.DraftClaim, ChatIntentType.DraftPersuade, ChatIntentType.DraftThreaten, ChatIntentType.DraftYield,
                ChatIntentType.TradeOffer, ChatIntentType.TradeDeceive, ChatIntentType.TradeAccept, ChatIntentType.TradeReject,
                ChatIntentType.TradeInsult, ChatIntentType.CombatTaunt, ChatIntentType.CombatPanic, ChatIntentType.CombatAlliance,
                ChatIntentType.VictoryBoast, ChatIntentType.DefeatSalty
            };

            foreach (var p in personalities)
            {
                foreach (var intent in coreIntents)
                {
                    var lines = bank.GetLines(p, intent, usePoliteMask: false);
                    Assert.IsNotNull(lines, $"Missing dialogue group for {p} / {intent}.");
                    Assert.GreaterOrEqual(lines.Count, 2, $"Need >=2 varied lines for {p} / {intent}.");
                    for (int i = 0; i < lines.Count; i++)
                    {
                        Assert.IsFalse(AIArena.Chat.AIMindPromptHelper.IsSilenceMarker(lines[i]), $"Silence marker leaked in {p}/{intent}: {lines[i]}");
                        Assert.IsFalse(lines[i].IndexOf("Section", StringComparison.OrdinalIgnoreCase) >= 0, $"English 'Section' found in {p}/{intent}: {lines[i]}");
                        Assert.IsFalse(lines[i].IndexOf("Round ", StringComparison.OrdinalIgnoreCase) >= 0, $"English 'Round' found in {p}/{intent}: {lines[i]}");
                    }
                }
            }

            // Cross-personality isolation test on an isolated synthetic bank
            var isolated = ScriptableObject.CreateInstance<DialogueBankSO>();
            isolated.Groups.Add(new DialogueTemplateGroup
            {
                Personality = AIPersonalityType.CheerfulSocial,
                Intent = ChatIntentType.VictoryBoast,
                IsMaskedPolite = false,
                Lines = new List<string> { "Hihi Bíp thắng!" }
            });
            string cocLine = isolated.PickLine(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.VictoryBoast, false, new System.Random(1));
            Assert.IsEmpty(cocLine, "DialogueBankSO must NEVER borrow another personality's voice!");
            UnityEngine.Object.DestroyImmediate(isolated);
        }

        [Test]
        public void SilenceMarker_BlocksEllipsisAndBlank_AndChatManagerBlocksSpokenSilence()
        {
            Assert.IsTrue(AIArena.Chat.AIMindPromptHelper.IsSilenceMarker("..."));
            Assert.IsTrue(AIArena.Chat.AIMindPromptHelper.IsSilenceMarker("…"));
            Assert.IsTrue(AIArena.Chat.AIMindPromptHelper.IsSilenceMarker("   ...   "));
            Assert.IsTrue(AIArena.Chat.AIMindPromptHelper.IsSilenceMarker("IM_LANG"));
            Assert.IsFalse(AIArena.Chat.AIMindPromptHelper.IsSilenceMarker("Chốt kèo nhé!"));

            var go = new GameObject("_TestSilenceGuard");
            var mgr = go.AddComponent<AIArena.Chat.ChatManager>();
            mgr.Initialize(null, null, DialogueBackendMode.OfflineVietnamese);

            Assert.IsNull(mgr.PostRawMessage(AIArena.Chat.ChatManager.PublicChannelId, 1, "Cọc", Color.red, "..."),
                "ChatManager must block '...' from ever printing as spoken chat.");
            Assert.AreEqual(0, mgr.GetChannel(AIArena.Chat.ChatManager.PublicChannelId).Messages.Count);

            // Core channel order must always pin Chung, Nội tâm, Bình luận first
            Assert.AreEqual(AIArena.Chat.ChatManager.PublicChannelId, mgr.Channels[0].ChannelId);
            Assert.AreEqual(AIArena.Chat.ChatManager.InnerThoughtChannelId, mgr.Channels[1].ChannelId);
            Assert.AreEqual(AIArena.Chat.ChatManager.CommentaryChannelId, mgr.Channels[2].ChannelId);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void ResponsiveLayout_DedicatedLeftChatZone_NeverOverlapsArena()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                "Assets/_Project/Scenes/MainArena.unity",
                UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                Canvas canvas = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    canvas = root.GetComponentInChildren<Canvas>(true);
                    if (canvas != null) break;
                }
                Assert.IsNotNull(canvas);

                var layoutCtrl = canvas.GetComponent<AIArena.UI.ResponsiveLayoutController>();
                var arenaRt = canvas.transform.Find("ArenaViewportRegion") as RectTransform;
                var modalRt = canvas.transform.Find("ModalOverlayLayer") as RectTransform;
                var leftChatRt = canvas.transform.Find("LeftChatDockHost/LeftChatPanel") as RectTransform;
                var dockCtrl = leftChatRt.GetComponent<AIArena.UI.FloatingWindowController>();

                Assert.IsNotNull(layoutCtrl);
                Assert.IsNotNull(arenaRt);
                Assert.IsNotNull(modalRt);
                Assert.IsNotNull(dockCtrl);

                // Open Left Chat -> MUST split side-by-side with zero overlap even on narrow/square viewports!
                dockCtrl.SetOpen(true);
                layoutCtrl.ApplyLayout(WindowLayoutMode.CornerBox);

                Assert.IsTrue(layoutCtrl.IsSideBySideSplitActive, "Chat MUST always occupy its own dedicated left zone when open.");
                Assert.GreaterOrEqual(arenaRt.offsetMin.x, 172f, "ArenaViewportRegion must begin strictly to the right of LeftChatPanel.");
                Assert.AreEqual(arenaRt.offsetMin.x, modalRt.offsetMin.x, 0.5f, "ModalOverlayLayer must align with Right Arena Zone.");
                Assert.LessOrEqual(leftChatRt.offsetMax.x, arenaRt.offsetMin.x + 0.5f, "LeftChatPanel must NEVER overlap ArenaViewportRegion.");

                // Close Left Chat -> Arena returns cleanly to full width
                dockCtrl.SetOpen(false);
                layoutCtrl.ApplyLayout(WindowLayoutMode.CornerBox);
                Assert.IsFalse(layoutCtrl.IsSideBySideSplitActive);
                Assert.AreEqual(0f, arenaRt.offsetMin.x, 0.5f);
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void DeathAnimationSprites_FinalFrameHasZeroStandingGhostPixels()
        {
            string[] heroes = { "Warrior", "Mage", "Archer", "Paladin" };
            foreach (string h in heroes)
            {
                string fullPath = System.IO.Path.GetFullPath($"Assets/_Project/Art/Pixelsmith/Heroes/{h}_Death.png");
                Assert.IsTrue(System.IO.File.Exists(fullPath), $"Missing {h}_Death.png");

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    tex.LoadImage(System.IO.File.ReadAllBytes(fullPath));
                    int cellW = 128;
                    int cellH = tex.height;
                    int lastFrameX = tex.width - cellW;
                    int upperOpaque = 0;

                    // Top 35% of final fallen frame (y from 65% to 100% in bottom-up Unity texture coords) must be 100% transparent!
                    int startY = Mathf.RoundToInt(cellH * 0.65f);
                    for (int y = startY; y < cellH; y++)
                    {
                        for (int x = lastFrameX; x < tex.width; x++)
                        {
                            if (tex.GetPixel(x, y).a > 0.1f) upperOpaque++;
                        }
                    }

                    Assert.AreEqual(0, upperOpaque, $"{h}_Death.png final frame still has {upperOpaque} standing ghost pixels in upper 35%!");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(tex);
                }
            }
        }

        private static HeroClassConfig CreateClass(HeroClassType type, int hp, int atk, int def, int maxMana = 0)
        {
            var cfg = ScriptableObject.CreateInstance<HeroClassConfig>();
            cfg.ClassType = type;
            cfg.MaxHp = hp;
            cfg.BaseAttack = atk;
            cfg.BaseDefense = def;
            cfg.MaxMana = maxMana;
            cfg.ManaRegenPerTurn = 15;
            cfg.BasicAttackManaGain = 10;
            return cfg;
        }

        private static HeroUnit CreateUnit(int id, string name, HeroClassConfig cfg)
        {
            var unit = new HeroUnit(id, name, new CurrencyWallet(id), new HeroInventory(id, 4));
            HeroFactory.ConfigureHeroClass(unit, cfg);
            unit.PrepareForRound();
            return unit;
        }
    }
}
