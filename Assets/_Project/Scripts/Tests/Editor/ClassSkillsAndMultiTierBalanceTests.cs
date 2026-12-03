using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.Combat;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Economy;
using NUnit.Framework;
using UnityEngine;

namespace AIArena.Tests
{
    public sealed class ClassSkillsAndMultiTierBalanceTests
    {
        private GameRulesConfig _rules;
        private CombatResolver _resolver;

        [SetUp]
        public void SetUp()
        {
            _rules = ScriptableObject.CreateInstance<GameRulesConfig>();
            _rules.BaseCritChance = 0f;
            _rules.DefenseScale = 50f;
            _resolver = new CombatResolver(_rules);
        }

        [TearDown]
        public void TearDown()
        {
            if (_rules != null) UnityEngine.Object.DestroyImmediate(_rules);
        }

        private static GameDatabaseConfig LoadDb()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            Assert.Greater(guids.Length, 0);
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        private static HeroUnit MakeUnit(int id, string name, HeroClassConfig cfg)
        {
            var u = new HeroUnit(id, name, new CurrencyWallet(id), new HeroInventory(id, 4));
            HeroFactory.ConfigureHeroClass(u, cfg);
            u.PrepareForRound();
            return u;
        }

        [Test]
        public void Warrior_ShieldBreaker_ShredsPaladinShield_AppliesArmorBreak_AndBypassesThorns()
        {
            var db = LoadDb();
            var war = MakeUnit(0, "War", db.GetClassConfig(HeroClassType.Warrior));
            var pal = MakeUnit(1, "Pal", db.GetClassConfig(HeroClassType.Paladin));
            var rng = new System.Random(10);

            // Equip Epic Thorns Shield on Paladin and charge Paladin's Aegis Shield
            WeaponConfig epicShield = db.Weapons.Find(w => w.RequiredClass == HeroClassType.Paladin && w.Rarity == ItemRarity.Epic);
            Assert.IsNotNull(epicShield);
            pal.Inventory.Equip(epicShield, HeroClassType.Paladin);
            pal.PrepareForRound();

            var all = new List<HeroUnit> { war, pal };
            pal.Behavior.ExecuteAction(pal, new CombatActionCommand { ActorAiId = 1, ActionType = CombatActionType.PaladinRaiseShield }, all, _resolver, rng);
            pal.PaladinState.RecordHit(50, attackerAiId: 2, selfAiId: 1);
            int defBefore = pal.EffectiveDefense;
            int warHpBefore = war.CurrentHp;

            war.Behavior.ExecuteAction(war, new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.WarriorShieldBreaker,
                TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);

            Assert.IsTrue(pal.Status.IsArmorBroken, "ShieldBreaker must apply Armor Break.");
            Assert.Less(pal.EffectiveDefense, defBefore, "Armor Break must lower EffectiveDefense.");
            Assert.Less(pal.ShieldAbsorbedDamage, 50 + 25, "ShieldBreaker must shred 35%+ of existing Paladin Shield charge.");
            Assert.AreEqual(2, pal.ShieldRemainingRounds, "ShieldBreaker must reduce active shield remaining duration by 1.");
            Assert.GreaterOrEqual(war.CurrentHp, warHpBefore, "ShieldBreaker must bypass melee Thorns.");
            Assert.Greater(war.WarriorShieldBreakerCooldown, 0);
        }

        [Test]
        public void Paladin_ShieldBash_SuppressesAtkAndCrit_AndInterruptsMageCombo()
        {
            var db = LoadDb();
            var pal = MakeUnit(0, "Pal", db.GetClassConfig(HeroClassType.Paladin));
            var mage = MakeUnit(1, "Mage", db.GetClassConfig(HeroClassType.Mage));
            var all = new List<HeroUnit> { pal, mage };
            var rng = new System.Random(11);

            // Mage begins channeling a combo
            mage.MageState.BeginChannel(new List<MageElement> { MageElement.Fire, MageElement.Lightning }, 0);
            Assert.IsTrue(mage.IsChannelingCombo);
            int mageAtkBefore = mage.EffectiveAttack;

            pal.Behavior.ExecuteAction(pal, new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.PaladinShieldBash,
                TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);

            Assert.IsFalse(mage.IsChannelingCombo, "Paladin Shield Bash must interrupt a channeling Mage combo.");
            Assert.Less(mage.EffectiveAttack, mageAtkBefore, "Paladin Shield Bash must reduce target ATK.");
            Assert.Greater(mage.Status.CritDebuffPercent, 0f, "Paladin Shield Bash must suppress target Crit chance.");
            Assert.Greater(pal.PaladinShieldBashCooldown, 0);
        }

        [Test]
        public void Archer_MarkedShot_AmplifiesAllIncomingDamage_AndMultiShotSupportsTwoTargetAvoidance()
        {
            var db = LoadDb();
            var arc = MakeUnit(0, "Arc", db.GetClassConfig(HeroClassType.Archer));
            var e1 = MakeUnit(1, "E1", db.GetClassConfig(HeroClassType.Warrior));
            var e2 = MakeUnit(2, "E2", db.GetClassConfig(HeroClassType.Mage));
            var e3 = MakeUnit(3, "E3", db.GetClassConfig(HeroClassType.Paladin));
            var all = new List<HeroUnit> { arc, e1, e2, e3 };
            var rng = new System.Random(12);

            // Verify selective 2-target MultiShot candidates exist alongside 3-target volley
            var avail = arc.Behavior.GetAvailableActions(arc, new List<HeroUnit> { e1, e2, e3 });
            Assert.IsTrue(avail.Exists(a => a.ActionType == CombatActionType.ArcherMultiShot && a.TargetAiIds.Count == 2),
                "Archer must have selective 2-target MultiShot options to avoid allies or shields.");
            Assert.IsTrue(avail.Exists(a => a.ActionType == CombatActionType.ArcherMarkedShot && a.TargetAiIds.Contains(1)));

            // Baseline basic attack damage on unmarked target
            int unmarkedDmg = _resolver.DealDamage(e2, e1, 30f, rng, armorPierce: 1f, canCrit: false);

            // Archer marks E1 -> next attack from ANY source deals +20% damage!
            arc.Behavior.ExecuteAction(arc, new CombatActionCommand
            {
                ActorAiId = 0,
                ActionType = CombatActionType.ArcherMarkedShot,
                TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);
            Assert.IsTrue(e1.Status.IsMarked);

            int markedDmg = _resolver.DealDamage(e2, e1, 30f, rng, armorPierce: 1f, canCrit: false);
            Assert.Greater(markedDmg, unmarkedDmg, "Marked ('Điểm Yếu') must increase incoming damage from any source.");
        }

        [Test]
        public void Mage_ScaledBurn_WaterSynergyMana_LightningVsShieldBonus_AndScaledHeal()
        {
            var db = LoadDb();
            var mage = MakeUnit(0, "Mage", db.GetClassConfig(HeroClassType.Mage));
            var pal = MakeUnit(1, "Pal", db.GetClassConfig(HeroClassType.Paladin));
            var all = new List<HeroUnit> { mage, pal };
            var rng = new System.Random(13);

            // Cast Fire -> Burn scales above flat base 4 with EffectiveAttack
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand
            {
                ActorAiId = 0, ActionType = CombatActionType.MageCastFire, TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);
            Assert.IsTrue(pal.Status.IsBurning);
            Assert.Greater(pal.Status.BurnDamagePerTurn, mage.ClassConfig.FireBurnDamagePerTurn,
                "Mage Burn must scale with EffectiveAttack/SpellPower.");

            // Cast Water into Burning target -> restores WaterSynergyManaGain (+12 MP)!
            int mpBeforeWater = mage.CurrentMana;
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand
            {
                ActorAiId = 0, ActionType = CombatActionType.MageCastWater, TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);
            int expectedMpAfter = mpBeforeWater - mage.ClassConfig.WaterManaCost + mage.ClassConfig.WaterSynergyManaGain;
            Assert.AreEqual(expectedMpAfter, mage.CurrentMana, "Water cast onto Burning target must grant +12 synergy MP.");

            // Cast Lightning into Shielded vs Unshielded Paladin -> +25% bonus raw before shield DR!
            mage.AddMana(80);
            mage.MageState.BeginTurn();
            mage.LightningCooldown = 0;
            pal.PrepareForRound();
            int dmgNormal = _resolver.DealDamage(mage, pal, mage.EffectiveAttack * mage.ClassConfig.LightningDamageMultiplier, rng, armorPierce: mage.ClassConfig.LightningArmorPierce, canCrit: false);

            pal.PrepareForRound();
            pal.Status.ResetForRound(0f, 0, firstHitBlockCharges: 0);
            pal.IsShieldActive = false;
            // Give Paladin 1 block charge and verify LightningVsShieldBonus triggers via MageBehavior vs shield!
            pal.PaladinState.Activate(3);
            int hpBeforeBolt = pal.CurrentHp;
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand
            {
                ActorAiId = 0, ActionType = CombatActionType.MageCastLightning, TargetAiIds = new List<int> { 1 }
            }, all, _resolver, rng);
            int shieldBoltDealt = hpBeforeBolt - pal.CurrentHp;
            // With 30% shield DR and +25% LightningVsShieldBonus, net ratio is 1.25 * 0.70 = 0.875x of unshielded (vs 0.70x without bonus!)
            Assert.Greater(shieldBoltDealt, Mathf.RoundToInt(dmgNormal * 0.76f),
                "Lightning must deal +25% bonus damage against an active Paladin Shield.");
        }

        [Test]
        public void Mage_ElementalReactions_VaporizeOverloadElectroCharge_AndArcaneWardStaffRegen()
        {
            var db = LoadDb();
            var mage = MakeUnit(0, "Mage", db.GetClassConfig(HeroClassType.Mage));
            var e1 = MakeUnit(1, "E1", db.GetClassConfig(HeroClassType.Paladin));
            var e2 = MakeUnit(2, "E2", db.GetClassConfig(HeroClassType.Warrior));
            var all = new List<HeroUnit> { mage, e1, e2 };
            var rng = new System.Random(21);

            // 1. Staff Tier Mana Regen is 0 when naked, and scales +2/+3/+5/+7 with matched Staff!
            Assert.AreEqual(0, MageBehavior.GetMatchedStaffTierManaRegen(mage), "Naked Mage must receive 0 staff tier mana regen.");
            var legStaff = db.Weapons.Find(w => w.RequiredClass == HeroClassType.Mage && w.Rarity == ItemRarity.Legendary);
            Assert.IsNotNull(legStaff);
            mage.Inventory.Equip(legStaff, HeroClassType.Mage);
            mage.PrepareForRound();
            Assert.Greater(MageBehavior.GetMatchedStaffTierManaRegen(mage), 0, "Matched Staff must grant tier mana regen.");

            // 2. Arcane Ward ('Lá Chắn Pháp Lực'): reduces incoming damage when >= 35% Mana vs 0 Mana!
            int dmgWithWard = _resolver.DealDamage(e2, mage, 40f, rng, armorPierce: 1f, canCrit: false);
            mage.TrySpendMana(mage.CurrentMana); // Empty mana -> Ward off!
            int dmgNoWard = _resolver.DealDamage(e2, mage, 40f, rng, armorPierce: 1f, canCrit: false);
            Assert.Less(dmgWithWard, dmgNoWard, "Arcane Ward must reduce incoming damage when Mage has >= 35% Mana.");

            // 3. Overload ('Quá Tải' = Fire + Lightning): consumes Burn and deals immediate extra damage!
            mage.PrepareForRound();
            e1.PrepareForRound();
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.MageCastFire, TargetAiIds = new List<int> { 1 } }, all, _resolver, rng);
            Assert.IsTrue(e1.Status.IsBurning);
            string overloadLog = mage.Behavior.ExecuteAction(mage, new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.MageCastLightning, TargetAiIds = new List<int> { 1 } }, all, _resolver, rng);
            Assert.IsFalse(e1.Status.IsBurning, "Overload must consume remaining Burn stacks.");
            Assert.IsTrue(overloadLog.Contains("QUÁ TẢI"), $"Expected Overload log, got: {overloadLog}");

            // 4. Electro-Charge ('Điện Cảm' = Water + Lightning): chains splash damage onto E2!
            mage.PrepareForRound();
            e1.PrepareForRound();
            e2.PrepareForRound();
            int e2HpBefore = e2.CurrentHp;
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.MageCastWater, TargetAiIds = new List<int> { 1 } }, all, _resolver, rng);
            Assert.IsTrue(e1.Status.IsWetOrDebuffed);
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.MageCastLightning, TargetAiIds = new List<int> { 1 } }, all, _resolver, rng);
            Assert.Less(e2.CurrentHp, e2HpBefore, "Electro-Charge must splash lightning damage onto another alive enemy.");

            // 5. Vaporize ('Bốc Hơi' = Water -> Fire): bonus damage + restores MP!
            mage.PrepareForRound();
            e1.PrepareForRound();
            mage.Behavior.ExecuteAction(mage, new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.MageCastWater, TargetAiIds = new List<int> { 1 } }, all, _resolver, rng);
            int mpBeforeFire = mage.CurrentMana;
            string vapLog = mage.Behavior.ExecuteAction(mage, new CombatActionCommand { ActorAiId = 0, ActionType = CombatActionType.MageCastFire, TargetAiIds = new List<int> { 1 } }, all, _resolver, rng);
            Assert.IsTrue(vapLog.Contains("BỐC HƠI"), $"Expected Vaporize log, got: {vapLog}");
            Assert.AreEqual(mpBeforeFire - mage.ClassConfig.FireManaCost + mage.ClassConfig.WaterSynergyManaGain, mage.CurrentMana);
        }

        [Test]
        public void SuddenDeathFrenzy_EscalatesDamageAndReducesHealingPastStartTurn()
        {
            var db = LoadDb();
            var war = MakeUnit(0, "War", db.GetClassConfig(HeroClassType.Warrior));
            var pal = MakeUnit(1, "Pal", db.GetClassConfig(HeroClassType.Paladin));
            var rng = new System.Random(14);

            _resolver.CurrentRoundTurnCount = 1;
            int dmgEarly = _resolver.DealDamage(war, pal, 20f, rng, armorPierce: 1f, canCrit: false);
            int healEarly = _resolver.HealUnit(pal, pal, 20);

            _resolver.CurrentRoundTurnCount = _rules.SuddenDeathStartTurn + _rules.SuddenDeathStepTurns * 2; // Step 3 (+30% dmg, -45% heal)
            pal.PrepareForRound();
            int dmgLate = _resolver.DealDamage(war, pal, 20f, rng, armorPierce: 1f, canCrit: false);
            pal.ApplyRawHpDamage(40);
            int healLate = _resolver.HealUnit(pal, pal, 20);

            Assert.Greater(dmgLate, dmgEarly, "Sudden Death Frenzy must increase damage in late turns.");
            Assert.Less(healLate, healEarly, "Sudden Death Frenzy must reduce healing in late turns.");
        }

        [Test]
        public void MultiTierEquippedBalance_CommonRareEpicLegendary_AllFourClassesBalanced()
        {
            var db = LoadDb();
            ItemRarity[] tiers = { ItemRarity.Common, ItemRarity.Rare, ItemRarity.Epic, ItemRarity.Legendary };

            foreach (ItemRarity rarity in tiers)
            {
                var wins = SimulateEquippedTier(db, rarity, rounds: 140, seed: 2026 + (int)rarity * 17);
                Debug.Log($"[Equipped Tier Balance: {rarity}] " +
                          $"War={wins[HeroClassType.Warrior] * 100f / 140:0.0}%, " +
                          $"Mage={wins[HeroClassType.Mage] * 100f / 140:0.0}%, " +
                          $"Arc={wins[HeroClassType.Archer] * 100f / 140:0.0}%, " +
                          $"Pal={wins[HeroClassType.Paladin] * 100f / 140:0.0}%");

                foreach (var kv in wins)
                {
                    float rate = kv.Value / 140f;
                    Assert.GreaterOrEqual(rate, 0.12f, $"{kv.Key} too weak at {rarity} tier ({rate:P1}).");
                    Assert.LessOrEqual(rate, 0.42f, $"{kv.Key} too dominant at {rarity} tier ({rate:P1}).");
                }
            }
        }

        [Test]
        public void FullRealSectionsBalance_60SectionsWithDropsShopAndDiplomacy_NoClassDominates()
        {
            var db = LoadDb();
            var resolver = new CombatResolver(db.Rules);
            var eval = new CpuUtilityEvaluator();
            var ruleProv = new RuleBasedIntentProvider();
            var rng = new System.Random(7777);
            var classes = new[] { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            var roundWins = new Dictionary<HeroClassType, int>
            {
                [HeroClassType.Warrior] = 0, [HeroClassType.Mage] = 0, [HeroClassType.Archer] = 0, [HeroClassType.Paladin] = 0
            };
            var secWins = new Dictionary<HeroClassType, int>
            {
                [HeroClassType.Warrior] = 0, [HeroClassType.Mage] = 0, [HeroClassType.Archer] = 0, [HeroClassType.Paladin] = 0
            };

            const int sections = 60;
            int totalRounds = 0;

            for (int sec = 0; sec < sections; sec++)
            {
                var mem = new AIMemoryStore(db.Personalities, false);
                var dip = new DiplomacyService(db.DiplomacyConfig, mem);
                var dropSvc = new WeaponDropService(db.Weapons, db.Economy);
                var shopSvc = new ShopService(db.Economy, dropSvc, db.Consumables);

                var agents = new List<AIAgent>(4);
                var heroes = new List<HeroUnit>(4);
                for (int i = 0; i < 4; i++)
                {
                    var p = db.Personalities[i];
                    var h = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                    h.ResetForNewSection(db.Economy.StartingCoinPerSection);
                    HeroFactory.ConfigureHeroClass(h, db.GetClassConfig(classes[(i + sec) % 4]));
                    heroes.Add(h);
                    agents.Add(new AIAgent(p, h, mem.GetProfile(i), eval));
                }
                resolver.AttachDiplomacy(dip, () => heroes, () => sec + 1, () => totalRounds);

                for (int rnd = 1; rnd <= 12; rnd++)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        var a = agents[i];
                        int eco = a.Hero.Inventory.ConsumePendingEcoCoinPayout();
                        if (eco > 0) a.Hero.Wallet.AddCoin(eco);
                        var w = dropSvc.RollDropCandidate(rng);
                        if (w != null)
                        {
                            if (a.DecideSellDirectDrop(w, shopSvc, rng)) shopSvc.SellDirectDropWeapon(a.AiId, w, a.Hero.Wallet);
                            else dropSvc.KeepDroppedWeapon(a.AiId, w, a.Hero.ClassType, a.Hero.Inventory);
                        }
                        shopSvc.GenerateShopForAI(a.AiId, rng);
                        a.PerformShopDecisions(shopSvc, rng, false);
                        a.Hero.PrepareForRound();
                    }

                    var slots = new List<KnownAiSlot> { new(0, "Bíp", true), new(1, "Cọc", true), new(2, "Mưu", true), new(3, "Keo", true) };
                    for (int i = 0; i < 4; i++)
                    {
                        var ctx = new IntentContext
                        {
                            SectionNumber = sec + 1, RoundNumber = rnd, AllAgents = agents, KnownSlots = slots,
                            Config = db.IntentConfig, Rng = new System.Random(rng.Next()), IncludeDiplomacySchema = true
                        };
                        agents[i].ApplyStrategicIntent(ruleProv.BuildDeterministicIntent(agents[i], ctx), db.IntentConfig);
                    }

                    resolver.CurrentRoundTurnCount = 0;
                    int[] order = TurnOrderRoller.RollTurnOrder(heroes, rng, out _);
                    ProposalResolver.RunPreCombatDiplomacyWindow(dip, order, agents, heroes, rng, false);

                    int idx = 0, turns = 0, g = 0;
                    HeroUnit winner = null;
                    while (turns < 60 && g++ < 220)
                    {
                        int alive = 0; HeroUnit last = null;
                        for (int k = 0; k < 4; k++) if (heroes[k].IsAlive) { alive++; last = heroes[k]; }
                        if (alive <= 1) { winner = last; break; }
                        var actor = heroes[order[idx++ % order.Length]];
                        if (!actor.IsAlive) continue;
                        turns++;
                        resolver.CurrentRoundTurnCount = turns;
                        dip.TickActorTurnStart(actor.AiId, heroes);
                        resolver.TickStartOfTurnStatus(actor, heroes);
                        if (!actor.IsAlive) continue;
                        if (actor.Behavior.OnTurnStart(actor, heroes, resolver, rng)) continue;
                        var cmd = agents[actor.AiId].ChooseCombatAction(heroes, rng, dip);
                        if (cmd != null) { actor.Behavior.ExecuteAction(actor, cmd, heroes, resolver, rng); agents[actor.AiId].DecayIntentForTurn(db.IntentConfig); }
                        if (actor.ClassType == HeroClassType.Mage && actor.IsAlive && MageBehavior.CanCastFollowUpSkill(actor))
                        {
                            var f = agents[actor.AiId].ChooseFollowUpCombatAction(heroes, rng, dip);
                            if (f != null) actor.Behavior.ExecuteAction(actor, f, heroes, resolver, rng);
                        }
                    }

                    totalRounds++;
                    dip.OnRoundEnded();
                    if (winner != null)
                    {
                        roundWins[winner.ClassType]++;
                        winner.RoundWins++;
                        for (int i = 0; i < 4; i++)
                            heroes[i].Wallet.AddCoin(heroes[i].AiId == winner.AiId ? db.Economy.RoundWinnerCoinReward : db.Economy.RoundLoserCoinReward);
                        if (winner.RoundWins >= 3) { secWins[winner.ClassType]++; break; }
                    }
                }
            }

            Debug.Log($"[Full 60-Section Balance ({totalRounds} rounds w/ Drops+Shop+Diplomacy)] " +
                      $"Rounds: War={roundWins[HeroClassType.Warrior] * 100f / totalRounds:0.0}%, Mage={roundWins[HeroClassType.Mage] * 100f / totalRounds:0.0}%, Arc={roundWins[HeroClassType.Archer] * 100f / totalRounds:0.0}%, Pal={roundWins[HeroClassType.Paladin] * 100f / totalRounds:0.0}% | " +
                      $"Sections: War={secWins[HeroClassType.Warrior] * 100f / sections:0.0}%, Mage={secWins[HeroClassType.Mage] * 100f / sections:0.0}%, Arc={secWins[HeroClassType.Archer] * 100f / sections:0.0}%, Pal={secWins[HeroClassType.Paladin] * 100f / sections:0.0}%");

            foreach (var kv in roundWins)
            {
                float rRate = kv.Value / (float)totalRounds;
                Assert.GreaterOrEqual(rRate, 0.16f, $"{kv.Key} round win rate too weak in full equipped sections ({rRate:P1}).");
                Assert.LessOrEqual(rRate, 0.35f, $"{kv.Key} round win rate too dominant in full equipped sections ({rRate:P1}).");
            }

            foreach (var kv in secWins)
            {
                float sRate = kv.Value / (float)sections;
                Assert.GreaterOrEqual(sRate, 0.12f, $"{kv.Key} section win rate too weak ({sRate:P1}).");
                Assert.LessOrEqual(sRate, 0.42f, $"{kv.Key} section win rate too dominant ({sRate:P1}).");
            }
        }

        private static Dictionary<HeroClassType, int> SimulateEquippedTier(GameDatabaseConfig db, ItemRarity rarity, int rounds, int seed)
        {
            var resolver = new CombatResolver(db.Rules);
            var eval = new CpuUtilityEvaluator();
            var ruleProv = new RuleBasedIntentProvider();
            var rng = new System.Random(seed);
            var classes = new[] { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            var wins = new Dictionary<HeroClassType, int>
            {
                [HeroClassType.Warrior] = 0, [HeroClassType.Mage] = 0, [HeroClassType.Archer] = 0, [HeroClassType.Paladin] = 0
            };

            for (int r = 0; r < rounds; r++)
            {
                var mem = new AIMemoryStore(db.Personalities, false);
                var dip = new DiplomacyService(db.DiplomacyConfig, mem);
                var agents = new List<AIAgent>(4);
                var heroes = new List<HeroUnit>(4);
                for (int i = 0; i < 4; i++)
                {
                    var p = db.Personalities[i];
                    var cls = classes[(i + r) % 4];
                    var h = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                    HeroFactory.ConfigureHeroClass(h, db.GetClassConfig(cls));
                    var w = db.Weapons.Find(x => x.RequiredClass == cls && x.Rarity == rarity);
                    if (w != null) h.Inventory.Equip(w, cls);
                    h.PrepareForRound();
                    heroes.Add(h);
                    agents.Add(new AIAgent(p, h, mem.GetProfile(i), eval));
                }
                resolver.CurrentRoundTurnCount = 0;
                resolver.AttachDiplomacy(dip, () => heroes, () => 1, () => 1);

                var slots = new List<KnownAiSlot> { new(0, "Bíp", true), new(1, "Cọc", true), new(2, "Mưu", true), new(3, "Keo", true) };
                for (int i = 0; i < 4; i++)
                {
                    var ctx = new IntentContext
                    {
                        SectionNumber = 1, RoundNumber = 1, AllAgents = agents, KnownSlots = slots,
                        Config = db.IntentConfig, Rng = new System.Random(rng.Next()), IncludeDiplomacySchema = true
                    };
                    agents[i].ApplyStrategicIntent(ruleProv.BuildDeterministicIntent(agents[i], ctx), db.IntentConfig);
                }

                int[] order = TurnOrderRoller.RollTurnOrder(heroes, rng, out _);
                ProposalResolver.RunPreCombatDiplomacyWindow(dip, order, agents, heroes, rng, false);

                int idx = 0, turns = 0, g = 0;
                while (turns < 60 && g++ < 220)
                {
                    int alive = 0; HeroUnit last = null;
                    for (int k = 0; k < 4; k++) if (heroes[k].IsAlive) { alive++; last = heroes[k]; }
                    if (alive <= 1) { if (last != null) wins[last.ClassType]++; break; }
                    var actor = heroes[order[idx++ % order.Length]];
                    if (!actor.IsAlive) continue;
                    turns++;
                    resolver.CurrentRoundTurnCount = turns;
                    dip.TickActorTurnStart(actor.AiId, heroes);
                    resolver.TickStartOfTurnStatus(actor, heroes);
                    if (!actor.IsAlive) continue;
                    if (actor.Behavior.OnTurnStart(actor, heroes, resolver, rng)) continue;
                    var cmd = agents[actor.AiId].ChooseCombatAction(heroes, rng, dip);
                    if (cmd != null) { actor.Behavior.ExecuteAction(actor, cmd, heroes, resolver, rng); agents[actor.AiId].DecayIntentForTurn(db.IntentConfig); }
                    if (actor.ClassType == HeroClassType.Mage && actor.IsAlive && MageBehavior.CanCastFollowUpSkill(actor))
                    {
                        var f = agents[actor.AiId].ChooseFollowUpCombatAction(heroes, rng, dip);
                        if (f != null) actor.Behavior.ExecuteAction(actor, f, heroes, resolver, rng);
                    }
                }
            }
            return wins;
        }
    }
}
