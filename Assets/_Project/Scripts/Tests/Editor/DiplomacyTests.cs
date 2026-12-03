using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Economy;
using NUnit.Framework;
using UnityEngine;

namespace AIArena.Tests
{
    public sealed class DiplomacyTests
    {
        private GameRulesConfig _rules;
        private DiplomacyConfigSO _dipCfg;
        private IntentConfigSO _intentCfg;

        [SetUp]
        public void SetUp()
        {
            _rules = ScriptableObject.CreateInstance<GameRulesConfig>();
            _rules.BaseCritChance = 0f;
            _rules.DefenseScale = 50f;
            _dipCfg = ScriptableObject.CreateInstance<DiplomacyConfigSO>();
            _intentCfg = ScriptableObject.CreateInstance<IntentConfigSO>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_rules != null) UnityEngine.Object.DestroyImmediate(_rules);
            if (_dipCfg != null) UnityEngine.Object.DestroyImmediate(_dipCfg);
            if (_intentCfg != null) UnityEngine.Object.DestroyImmediate(_intentCfg);
        }

        private static GameDatabaseConfig LoadDb()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            Assert.Greater(guids.Length, 0);
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        private static List<HeroUnit> Build4Heroes(GameDatabaseConfig db)
        {
            var classes = new[] { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            var heroes = new List<HeroUnit>(4);
            for (int i = 0; i < 4; i++)
            {
                var p = db.Personalities[i];
                var h = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(h, db.GetClassConfig(classes[i]));
                h.PrepareForRound();
                heroes.Add(h);
            }
            return heroes;
        }

        // 1. Pact lifecycle: Ceasefire expires cleanly after exact turns (+Trust, no penalty);
        //    Alliance dissolves on round end, elimination, or when <= 2 alive.
        [Test]
        public void PactLifecycle_CeasefireExpiresHonored_AllianceDissolvesOnFinalTwoOrElimination()
        {
            var db = LoadDb();
            var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
            var dip = new DiplomacyService(_dipCfg, mem);
            var heroes = Build4Heroes(db);

            float trustABBefore = dip.Trust.GetTrust(0, 1);
            float trustBABefore = dip.Trust.GetTrust(1, 0);

            _dipCfg.CeasefireTurns = 2;
            var cf = dip.CreatePact(0, "Bíp", 1, "Cọc", PactType.Ceasefire, currentTurn: 1);
            Assert.IsNotNull(cf);
            Assert.IsNotNull(dip.GetActivePactBetween(0, 1));

            // Turn 1 of initiator (0) -> 1 turn left
            dip.TickActorTurnStart(0, heroes);
            Assert.IsNotNull(dip.GetActivePactBetween(0, 1));
            // Turn 2 of initiator (0) -> 0 left -> expires cleanly honored (+TrustHonoredDelta, NO Wanted!)
            dip.TickActorTurnStart(0, heroes);
            Assert.IsNull(dip.GetActivePactBetween(0, 1));
            Assert.IsFalse(dip.IsWanted(0, out _));
            Assert.AreEqual(trustABBefore + _dipCfg.TrustHonoredDelta, dip.Trust.GetTrust(0, 1), 0.001f);
            Assert.AreEqual(trustBABefore + _dipCfg.TrustHonoredDelta, dip.Trust.GetTrust(1, 0), 0.001f);

            // Alliance dissolves cleanly when a member dies (no betrayal penalty)
            dip.CreatePact(0, "Bíp", 2, "Mưu", PactType.Alliance, currentTurn: 3);
            Assert.IsTrue(dip.HasActiveAlliance(0, out int ally));
            Assert.AreEqual(2, ally);
            heroes[2].ApplyRawHpDamage(9999);
            dip.OnUnitKilled(heroes[1], heroes[2], heroes);
            Assert.IsNull(dip.GetActivePactBetween(0, 2));
            Assert.IsFalse(dip.IsWanted(0, out _));

            // Alliance dissolves cleanly when <= 2 heroes remain alive
            heroes[2].PrepareForRound();
            dip.CreatePact(0, "Bíp", 1, "Cọc", PactType.Alliance, currentTurn: 4);
            heroes[2].ApplyRawHpDamage(9999);
            heroes[3].ApplyRawHpDamage(9999);
            dip.DissolvePactsForDeadOrFinalTwo(heroes);
            Assert.IsNull(dip.GetActivePactBetween(0, 1), "Alliance must dissolve cleanly when <= 2 heroes remain.");
        }

        // 2. Betrayal detection: attacking pact partner with >=3 alive => Betrayal;
        //    attacking when only 2 alive => NOT betrayal; attacking non-partner => NOT betrayal.
        [Test]
        public void BetrayalDetection_TriggersWhen3PlusAlive_NotInFinal2_NotWithoutPact()
        {
            var db = LoadDb();
            var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
            var dip = new DiplomacyService(_dipCfg, mem);
            var heroes = Build4Heroes(db);

            // A) No pact -> no betrayal
            dip.OnAttackBeforeDamage(heroes[0], heroes[1], heroes, 1, 1, out float m0, out bool b0, out _);
            Assert.IsFalse(b0);
            Assert.AreEqual(1f, m0, 0.001f);

            // B) Active pact with >= 3 alive -> BETRAYAL!
            dip.CreatePact(0, "Bíp", 1, "Cọc", PactType.Alliance, currentTurn: 1);
            int betrayalEvents = 0;
            Action<DiplomacyBetrayalEvent> onBetray = _ => betrayalEvents++;
            EventBus.Instance.Subscribe(onBetray);
            try
            {
                dip.OnAttackBeforeDamage(heroes[0], heroes[1], heroes, 1, 1, out float m1, out bool b1, out _);
                Assert.IsTrue(b1, "Attacking an active pact partner when >= 3 alive MUST trigger Betrayal.");
                Assert.AreEqual(1f + _dipCfg.BackstabBonusPercent, m1, 0.001f);
                Assert.AreEqual(1, betrayalEvents);
            }
            finally
            {
                EventBus.Instance.Unsubscribe(onBetray);
            }

            // C) Active pact when only 2 heroes alive -> dissolves cleanly, NOT betrayal!
            dip.ResetForNewRoundStart();
            dip.CreatePact(0, "Bíp", 1, "Cọc", PactType.Alliance, currentTurn: 1);
            heroes[2].ApplyRawHpDamage(9999);
            heroes[3].ApplyRawHpDamage(9999);
            dip.OnAttackBeforeDamage(heroes[0], heroes[1], heroes, 1, 1, out float m2, out bool b2, out _);
            Assert.IsFalse(b2, "Attacking in final 1v1 must NOT trigger Betrayal.");
            Assert.AreEqual(1f, m2, 0.001f);
            Assert.IsNull(dip.GetActivePactBetween(0, 1));
        }

        // 3. Consequences: BackstabBonus first hit ONLY, FocusFireBonus through CombatResolver,
        //    Trust victim & witness deltas (public vs secret), Wanted duration & one-time kill bounty, CoreMilestone.
        [Test]
        public void BetrayalConsequences_BackstabFirstHitOnly_TrustWitness_WantedBountyOnce_CoreMilestone()
        {
            var db = LoadDb();
            var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
            var dip = new DiplomacyService(_dipCfg, mem);
            var heroes = Build4Heroes(db);
            var resolver = new CombatResolver(_rules);
            resolver.AttachDiplomacy(dip, () => heroes, () => 2, () => 1);
            var rng = new System.Random(55);

            // Baseline damage from 0 -> 1 with NO pact
            int baselineDmg = resolver.DealDamage(heroes[0], heroes[1], 40f, rng, armorPierce: 1f, canCrit: false);
            heroes[1].PrepareForRound();

            // FocusFireBonus test: 0 & 2 are Allies; 2 hits 3, then 0 hits 3 -> +8% FocusFire!
            dip.CreatePact(0, "Bíp", 2, "Mưu", PactType.Alliance, currentTurn: 1);
            resolver.DealDamage(heroes[2], heroes[3], 40f, rng, armorPierce: 1f, canCrit: false);
            int focusDmg = resolver.DealDamage(heroes[0], heroes[3], 40f, rng, armorPierce: 1f, canCrit: false);
            Assert.Greater(focusDmg, baselineDmg, "Alliance FocusFireBonus must increase damage via CombatResolver.");

            // Betrayal test (public pact between 0 & 2 -> 0 attacks 2)
            float trustVictimBefore = dip.Trust.GetTrust(2, 0);
            float trustWitnessBefore = dip.Trust.GetTrust(1, 0);
            float maskBefore = mem.GetProfile(0).CivilityMask;

            int firstBetrayDmg = resolver.DealDamage(heroes[0], heroes[2], 40f, rng, armorPierce: 1f, canCrit: false);
            int secondHitDmg = resolver.DealDamage(heroes[0], heroes[2], 40f, rng, armorPierce: 1f, canCrit: false);

            Assert.Greater(firstBetrayDmg, baselineDmg, "First betrayal hit must apply +25% BackstabBonus.");
            Assert.AreEqual(baselineDmg, secondHitDmg, "Second hit after betrayal must NOT receive BackstabBonus again.");

            Assert.AreEqual(Mathf.Clamp(trustVictimBefore + _dipCfg.TrustBetrayalVictimDelta, -1f, 1f), dip.Trust.GetTrust(2, 0), 0.001f);
            Assert.AreEqual(Mathf.Clamp(trustWitnessBefore + _dipCfg.TrustBetrayalWitnessDelta, -1f, 1f), dip.Trust.GetTrust(1, 0), 0.001f);
            Assert.Less(mem.GetProfile(0).CivilityMask, maskBefore, "Betrayer CivilityMask must decay.");

            // Victim gets CoreMilestone pinned!
            Assert.IsTrue(mem.GetProfile(2).CoreMilestones.Exists(m => m.EventType == EpisodicEventType.DiplomacyBetrayed && m.OtherAiId == 0),
                "Victim must pin an immortal CoreMilestone for betrayal.");

            // Wanted status attached for exact duration & bounty paid strictly ONCE on kill!
            Assert.IsTrue(dip.IsWanted(0, out WantedEntry w));
            Assert.AreEqual(_dipCfg.WantedDurationRounds, w.RemainingRounds);
            int killerCoinBefore = heroes[1].Wallet.Coin;
            heroes[0].ApplyRawHpDamage(heroes[0].CurrentHp - 5);
            resolver.DealDamage(heroes[1], heroes[0], 50f, rng, armorPierce: 1f, canCrit: false); // Kills Wanted AI 0!
            Assert.IsFalse(heroes[0].IsAlive);
            Assert.AreEqual(killerCoinBefore + _dipCfg.WantedKillRewardCoin, heroes[1].Wallet.Coin, "Killer must receive exact Wanted bounty.");
            Assert.IsFalse(dip.IsWanted(0, out _));
            Assert.AreEqual(0, dip.OnUnitKilled(heroes[1], heroes[0], heroes), "Wanted bounty must NEVER be paid twice.");

            // Secret pact betrayal does NOT penalize 3rd-party witness Trust!
            heroes[0].PrepareForRound();
            heroes[2].PrepareForRound();
            dip.ResetForNewSection();
            float witnessBeforeSecret = dip.Trust.GetTrust(3, 1);
            dip.CreatePact(1, "Cọc", 2, "Mưu", PactType.Ceasefire, currentTurn: 1, isSecret: true);
            resolver.DealDamage(heroes[1], heroes[2], 20f, rng, armorPierce: 1f, canCrit: false);
            Assert.AreEqual(witnessBeforeSecret, dip.Trust.GetTrust(3, 1), 0.0001f, "Secret pact betrayal must hide from 3rd party witness.");
        }

        // 4. Proposals: max 1/AI/turn, cooldown after betrayal, dead target blocked,
        //    AcceptScore responds properly to Trust, common threat, Wanted, and past betrayals.
        [Test]
        public void ProposalResolver_EnforcesLimitsCooldownAlive_AndAcceptScoreDirections()
        {
            var db = LoadDb();
            var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
            var dip = new DiplomacyService(_dipCfg, mem);
            var heroes = Build4Heroes(db);
            var eval = new CpuUtilityEvaluator();
            var agents = new List<AIAgent>(4);
            for (int i = 0; i < 4; i++) agents.Add(new AIAgent(db.Personalities[i], heroes[i], mem.GetProfile(i), eval));

            // AcceptScore direction checks (no RNG noise -> rng = null)
            dip.Trust.AdjustTrust(1, 0, 0.55f); // High trust
            float scoreHighTrust = ProposalResolver.ComputeAcceptScore(agents[0], agents[1], PactType.Alliance, dip, agents, null);
            dip.Trust.AdjustTrust(1, 0, -1.20f); // Low trust
            float scoreLowTrust = ProposalResolver.ComputeAcceptScore(agents[0], agents[1], PactType.Alliance, dip, agents, null);
            Assert.Greater(scoreHighTrust, scoreLowTrust, "Higher Trust must increase AcceptScore.");

            // Common threat leader boosts AcceptScore
            float scoreNoThreat = ProposalResolver.ComputeAcceptScore(agents[0], agents[1], PactType.Alliance, dip, agents, null);
            heroes[2].RoundWins = 2;
            float scoreWithThreat = ProposalResolver.ComputeAcceptScore(agents[0], agents[1], PactType.Alliance, dip, agents, null);
            Assert.Greater(scoreWithThreat, scoreNoThreat, "Common leader threat must increase AcceptScore.");

            // Wanted proposer drops AcceptScore
            dip.State.WantedList.Add(new WantedEntry { AiId = 0, DisplayName = "Bíp", RemainingRounds = 2, BountyCoin = 8 });
            float scoreWanted = ProposalResolver.ComputeAcceptScore(agents[0], agents[1], PactType.Alliance, dip, agents, null);
            Assert.Less(scoreWanted, scoreWithThreat, "Wanted proposer must suffer AcceptScore penalty.");
            dip.State.WantedList.Clear();

            // Dead target blocked
            heroes[3].ApplyRawHpDamage(9999);
            Assert.IsFalse(dip.CanCreatePact(0, 3, PactType.Ceasefire, heroes), "Cannot propose to an eliminated hero.");
            heroes[3].PrepareForRound();

            // Max 1 proposal per AI per turn
            var o1 = ProposalResolver.TryProcessProposal(agents[0], agents[2], PactType.Ceasefire, dip, agents, heroes, 1, new System.Random(1));
            var o2 = ProposalResolver.TryProcessProposal(agents[0], agents[3], PactType.Ceasefire, dip, agents, heroes, 1, new System.Random(2));
            Assert.IsTrue(o1.Executed);
            Assert.IsFalse(o2.Executed, "Max 1 proposal per AI per turn must be enforced.");

            // Cooldown blocks proposals after betrayal until turns tick down
            dip.ClearProposalTurnFlags();
            dip.SetCooldown(0, 2);
            Assert.IsFalse(dip.CanCreatePact(0, 3, PactType.Alliance, heroes), "Cooldown must block new proposals.");
            dip.TickActorTurnStart(0, heroes); // 1 left
            Assert.IsFalse(dip.CanCreatePact(0, 3, PactType.Alliance, heroes));
            dip.TickActorTurnStart(0, heroes); // 0 left -> unlocked!
            Assert.IsTrue(dip.CanCreatePact(0, 3, PactType.Alliance, heroes));
        }

        // 5. Determinism: identical seed + identical state produces identical diplomacy event sequence.
        [Test]
        public void Diplomacy_SameSeedAndState_ProducesIdenticalSequence()
        {
            var db = LoadDb();
            string traceA = RunDeterministicDiplomacyTrace(db, _dipCfg, _intentCfg, seed: 8888);
            string traceB = RunDeterministicDiplomacyTrace(db, _dipCfg, _intentCfg, seed: 8888);
            Assert.IsFalse(string.IsNullOrEmpty(traceA));
            Assert.AreEqual(traceA, traceB, "Same seed and state must produce exact same diplomacy event trace.");
        }

        // 6. Intent diplomacy block: validator cleans bad names/types/triggers; RuleBased generates valid diplomacy offline.
        [Test]
        public void IntentValidator_DiplomacyBlock_DropsInvalidAndRuleBasedGeneratesDiplomacy()
        {
            var slots = new List<KnownAiSlot>
            {
                new(0, "Bíp", true), new(1, "Cọc", true), new(2, "Mưu", true), new(3, "Keo", false)
            };

            const string raw =
                "{\"version\":1,\"targets\":[{\"name\":\"Cọc\",\"priority\":0.8}],\"aggression\":0.6,\"caution\":0.4,\"greed\":0.3," +
                "\"diplomacy\":{\"propose\":[{\"to\":\"Mưu\",\"type\":\"Alliance\"},{\"to\":\"Bíp\",\"type\":\"Alliance\"},{\"to\":\"Keo\",\"type\":\"Ceasefire\"},{\"to\":\"Cọc\",\"type\":\"InvalidType\"}]," +
                "\"betray_plan\":{\"target\":\"Mưu\",\"trigger\":\"when_2_left\"}}}";

            var parsed = IntentValidator.ParseAndValidate(raw, selfAiId: 0, slots, _intentCfg, IntentSource.Llm);
            Assert.IsNotNull(parsed);
            Assert.IsNotNull(parsed.diplomacy);
            Assert.AreEqual(1, parsed.diplomacy.propose.Count, "Self, dead target, and invalid pact type must be dropped.");
            Assert.AreEqual(2, parsed.diplomacy.propose[0].targetAiId);
            Assert.AreEqual("Alliance", parsed.diplomacy.propose[0].type);
            Assert.IsNotNull(parsed.diplomacy.betray_plan);
            Assert.AreEqual("when_2_left", parsed.diplomacy.betray_plan.trigger);

            // Invalid trigger drops betray_plan cleanly
            const string badTrigger = "{\"version\":1,\"diplomacy\":{\"betray_plan\":{\"target\":\"Mưu\",\"trigger\":\"hack_win\"}}}";
            var parsedBad = IntentValidator.ParseAndValidate(badTrigger, 0, slots, _intentCfg, IntentSource.Llm);
            Assert.IsNull(parsedBad.diplomacy.betray_plan);

            // RuleBasedIntentProvider generates diplomacy offline when IncludeDiplomacySchema = true
            var db = LoadDb();
            var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
            var heroes = Build4Heroes(db);
            var eval = new CpuUtilityEvaluator();
            var agents = new List<AIAgent>(4);
            for (int i = 0; i < 4; i++) agents.Add(new AIAgent(db.Personalities[i], heroes[i], mem.GetProfile(i), eval));
            heroes[1].RoundWins = 2; // Clear common threat Cọc!

            var ruleProv = new RuleBasedIntentProvider();
            bool anyGenerated = false;
            for (int s = 0; s < 12; s++)
            {
                var ctx = new IntentContext
                {
                    SectionNumber = 1, RoundNumber = 2, AllAgents = agents,
                    KnownSlots = new List<KnownAiSlot> { new(0, "Bíp", true), new(1, "Cọc", true), new(2, "Mưu", true), new(3, "Keo", true) },
                    Config = _intentCfg, Rng = new System.Random(100 + s), IncludeDiplomacySchema = true
                };
                var intent = ruleProv.BuildDeterministicIntent(agents[2], ctx);
                if (intent.diplomacy != null && intent.diplomacy.propose != null && intent.diplomacy.propose.Count > 0)
                {
                    anyGenerated = true;
                    break;
                }
            }
            Assert.IsTrue(anyGenerated, "RuleBasedIntentProvider must generate valid offline diplomacy proposals.");
        }

        // 7. Persistence: active pacts, Wanted entries, and cooldowns serialize and restore mid-section cleanly.
        [Test]
        public void DiplomacyPersistence_SavesAndRestoresPactsWantedAndCooldowns()
        {
            const string testFile = "_test_diplomacy_progress.json";
            try
            {
                var db = LoadDb();
                var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
                var dip = new DiplomacyService(_dipCfg, mem);
                dip.CreatePact(0, "Bíp", 2, "Mưu", PactType.Alliance, currentTurn: 2);
                dip.CreatePact(1, "Cọc", 3, "Keo", PactType.Ceasefire, currentTurn: 3);
                dip.SetCooldown(1, 2);
                dip.State.WantedList.Add(new WantedEntry { AiId = 1, DisplayName = "Cọc", RemainingRounds = 2, BountyCoin = 8, BetrayedVictimAiId = 0 });

                var snap = new SectionProgressSaveData
                {
                    HasActiveSection = true,
                    SectionNumber = 2,
                    RoundNumber = 2,
                    CurrentPhase = GamePhaseType.Combat,
                    DiplomacyStateJson = JsonUtility.ToJson(dip.State)
                };

                Assert.IsTrue(SaveSystem.Save(testFile, snap));
                var loaded = SaveSystem.LoadOrCreate<SectionProgressSaveData>(testFile);
                var restoredState = JsonUtility.FromJson<DiplomacyState>(loaded.DiplomacyStateJson);

                var dip2 = new DiplomacyService(_dipCfg, mem);
                dip2.RestoreState(restoredState);

                Assert.AreEqual(2, dip2.State.ActivePacts.Count);
                Assert.IsTrue(dip2.HasActiveAlliance(0, out int ally) && ally == 2);
                Assert.IsTrue(dip2.IsWanted(1, out WantedEntry w) && w.RemainingRounds == 2 && w.BountyCoin == 8);
                Assert.AreEqual(2, dip2.GetCooldownTurns(1));
            }
            finally
            {
                SaveSystem.Delete(testFile);
            }
        }

        // 8. 160-Round FFA Simulation with Diplomacy + StrategicIntent enabled:
        //    - 4-class win rates remain balanced [12%, 42%]
        //    - Alliance rate > 0
        //    - Betrayal rate among formed pacts is strictly between 5% and 60%
        //    - Zero infinite loops!
        [Test]
        public void FourClassBalance_WithDiplomacyEnabled_BalancedAlliancesAndBetrayalRate()
        {
            var db = LoadDb();
            var dipCfg = db.DiplomacyConfig != null ? db.DiplomacyConfig : _dipCfg;
            var intentCfg = db.IntentConfig != null ? db.IntentConfig : _intentCfg;
            var simResolver = new CombatResolver(db.Rules);
            var evaluator = new CpuUtilityEvaluator();
            var ruleProvider = new RuleBasedIntentProvider();
            var rng = new System.Random(202612);

            var classes = new[] { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            var wins = new Dictionary<HeroClassType, int>
            {
                [HeroClassType.Warrior] = 0,
                [HeroClassType.Mage] = 0,
                [HeroClassType.Archer] = 0,
                [HeroClassType.Paladin] = 0
            };

            const int totalRounds = 160;
            int roundsWithAlliance = 0;
            int totalAlliancesFormed = 0;
            int totalAllianceBetrayals = 0;
            int totalBountiesClaimed = 0;
            int maxTurnsObserved = 0;

            Action<DiplomacyPactChangedEvent> onPact = e =>
            {
                if (e.Status == PactStatus.Active && e.Type == PactType.Alliance) totalAlliancesFormed++;
            };
            Action<DiplomacyBetrayalEvent> onBetray = e =>
            {
                if (e.BrokenPactType == PactType.Alliance) totalAllianceBetrayals++;
            };
            Action<WantedStatusChangedEvent> onWanted = e =>
            {
                if (!e.IsWanted && e.ClaimedByAiId >= 0) totalBountiesClaimed++;
            };

            EventBus.Instance.Subscribe(onPact);
            EventBus.Instance.Subscribe(onBetray);
            EventBus.Instance.Subscribe(onWanted);
            try
            {
                // Persist memory across 4-round sections so Trust, CivilityMask, and grudges evolve organically!
                AIMemoryStore mem = null;
                DiplomacyService dip = null;

                for (int r = 0; r < totalRounds; r++)
                {
                    int roundInSection = (r % 4) + 1;
                    if (roundInSection == 1)
                    {
                        mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
                        dip = new DiplomacyService(dipCfg, mem);
                    }

                    var agents = new List<AIAgent>(4);
                    var heroes = new List<HeroUnit>(4);
                    for (int i = 0; i < 4; i++)
                    {
                        var p = db.Personalities[i];
                        var cls = classes[(i + r) % 4];
                        var hero = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                        HeroFactory.ConfigureHeroClass(hero, db.GetClassConfig(cls));
                        hero.PrepareForRound();
                        hero.RoundWins = (roundInSection > 1 && i == (r % 4)) ? 1 : 0;
                        heroes.Add(hero);
                        var prof = mem.GetProfile(i);
                        agents.Add(new AIAgent(p, hero, prof, evaluator));
                    }

                    simResolver.AttachDiplomacy(dip, () => heroes, () => 1 + r / 4, () => roundInSection);

                    var slots = new List<KnownAiSlot>
                    {
                        new(0, "Bíp", true), new(1, "Cọc", true), new(2, "Mưu", true), new(3, "Keo", true)
                    };
                    for (int i = 0; i < 4; i++)
                    {
                        var ctx = new IntentContext
                        {
                            SectionNumber = 1 + r / 4,
                            RoundNumber = roundInSection,
                            AllAgents = agents,
                            KnownSlots = slots,
                            Config = intentCfg,
                            Rng = new System.Random(rng.Next()),
                            IncludeDiplomacySchema = true,
                            WantedAiId = dip.GetFirstWantedAiId(),
                            IsOnPactCooldown = dip.IsOnCooldown(i)
                        };
                        agents[i].ApplyStrategicIntent(ruleProvider.BuildDeterministicIntent(agents[i], ctx), intentCfg);
                    }

                    int alliancesBeforeRound = totalAlliancesFormed;
                    int[] order = TurnOrderRoller.RollTurnOrder(heroes, rng, out _);
                    ProposalResolver.RunPreCombatDiplomacyWindow(dip, order, agents, heroes, rng, postChat: false);

                    int idx = 0;
                    int turns = 0;
                    int safetyGuard = 0;
                    simResolver.CurrentRoundTurnCount = 0;
                    while (turns < 60 && safetyGuard++ < 200)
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
                        turns++;
                        simResolver.CurrentRoundTurnCount = turns;
                        AIAgent ag = agents[actor.AiId];

                        dip.TickActorTurnStart(actor.AiId, heroes);
                        ProposalResolver.TryRunTurnStartProposal(dip, ag, agents, heroes, turns, rng, postChat: false);

                        simResolver.TickStartOfTurnStatus(actor, heroes);
                        if (!actor.IsAlive) continue;
                        bool consumed = actor.Behavior.OnTurnStart(actor, heroes, simResolver, rng);
                        if (consumed) continue;

                        var cmd = ag.ChooseCombatAction(heroes, rng, dip);
                        if (cmd != null)
                        {
                            actor.Behavior.ExecuteAction(actor, cmd, heroes, simResolver, rng);
                            ag.DecayIntentForTurn(intentCfg);
                        }

                        if (actor.ClassType == HeroClassType.Mage && actor.IsAlive && MageBehavior.CanCastFollowUpSkill(actor))
                        {
                            var follow = ag.ChooseFollowUpCombatAction(heroes, rng, dip);
                            if (follow != null) actor.Behavior.ExecuteAction(actor, follow, heroes, simResolver, rng);
                        }
                    }

                    if (turns > maxTurnsObserved) maxTurnsObserved = turns;
                    Assert.Less(turns, 60, $"Round {r} hit turn limit (possible stall/loop).");

                    if (totalAlliancesFormed > alliancesBeforeRound) roundsWithAlliance++;
                    dip.OnRoundEnded();
                    for (int i = 0; i < 4; i++)
                    {
                        mem.RecordRoundOutcome(i, heroes[i].IsAlive, -1, db.Personalities[i].MaskDecaySpeed);
                    }
                }
            }
            finally
            {
                EventBus.Instance.Unsubscribe(onPact);
                EventBus.Instance.Unsubscribe(onBetray);
                EventBus.Instance.Unsubscribe(onWanted);
            }

            float allianceRoundRate = roundsWithAlliance / (float)totalRounds;
            float betrayalRate = totalAlliancesFormed > 0 ? totalAllianceBetrayals / (float)totalAlliancesFormed : 0f;

            Debug.Log($"[Part 2 Balance 160-Round FFA + Diplomacy] " +
                      $"Warrior={wins[HeroClassType.Warrior]} ({wins[HeroClassType.Warrior] * 100f / totalRounds:0.0}%), " +
                      $"Mage={wins[HeroClassType.Mage]} ({wins[HeroClassType.Mage] * 100f / totalRounds:0.0}%), " +
                      $"Archer={wins[HeroClassType.Archer]} ({wins[HeroClassType.Archer] * 100f / totalRounds:0.0}%), " +
                      $"Paladin={wins[HeroClassType.Paladin]} ({wins[HeroClassType.Paladin] * 100f / totalRounds:0.0}%) | " +
                      $"RoundsWithAlliance={roundsWithAlliance}/{totalRounds} ({allianceRoundRate:P1}), " +
                      $"Alliances={totalAlliancesFormed}, Betrayals={totalAllianceBetrayals} ({betrayalRate:P1}), " +
                      $"BountiesClaimed={totalBountiesClaimed}, MaxTurns={maxTurnsObserved}");

            foreach (var kv in wins)
            {
                float rate = kv.Value / (float)totalRounds;
                Assert.GreaterOrEqual(rate, 0.12f, $"{kv.Key} too weak with Diplomacy ({rate:P1}).");
                Assert.LessOrEqual(rate, 0.42f, $"{kv.Key} too dominant with Diplomacy ({rate:P1}).");
            }

            Assert.Greater(roundsWithAlliance, 0, "Diplomacy must form real Alliances across FFA rounds.");
            Assert.GreaterOrEqual(betrayalRate, 0.05f, $"Betrayal rate too low ({betrayalRate:P1} — alliances never broken).");
            Assert.LessOrEqual(betrayalRate, 0.60f, $"Betrayal rate too high ({betrayalRate:P1} — alliances always broken).");
        }

        // 9. Master Toggle & Economy Integrity: EnableDiplomacy == false yields 0 diplomacy side effects (exact Part 1 parity),
        //    and Wanted kill reward keeps wallet/VCoin invariants intact.
        [Test]
        public void Diplomacy_DisabledToggleMatchesPart1_AndWantedBountyPreservesEconomyIntegrity()
        {
            var db = LoadDb();
            var disabledCfg = ScriptableObject.CreateInstance<DiplomacyConfigSO>();
            disabledCfg.EnableDiplomacy = false;
            try
            {
                var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
                var dip = new DiplomacyService(disabledCfg, mem);
                var heroes = Build4Heroes(db);
                var eval = new CpuUtilityEvaluator();
                var agents = new List<AIAgent>(4);
                for (int i = 0; i < 4; i++) agents.Add(new AIAgent(db.Personalities[i], heroes[i], mem.GetProfile(i), eval));

                Assert.IsFalse(dip.IsEnabled);
                Assert.IsFalse(dip.CanCreatePact(0, 1, PactType.Alliance, heroes));
                Assert.IsNull(dip.CreatePact(0, "Bíp", 1, "Cọc", PactType.Alliance, 1));
                Assert.AreEqual(0, ProposalResolver.RunPreCombatDiplomacyWindow(dip, new[] { 0, 1, 2, 3 }, agents, heroes, new System.Random(7)));

                // Verify ChooseCombatAction produces identical choices with disabled Diplomacy vs null Diplomacy!
                var cWithNull = agents[0].ChooseCombatAction(heroes, new System.Random(999), diplomacy: null);
                var cWithDisabled = agents[0].ChooseCombatAction(heroes, new System.Random(999), diplomacy: dip);
                Assert.AreEqual(cWithNull.ActionType, cWithDisabled.ActionType);
                CollectionAssert.AreEqual(cWithNull.TargetAiIds, cWithDisabled.TargetAiIds);

                // Verify Wanted kill reward only adds Coin (never mutates VCoin) and resets cleanly on new section!
                var enabledDip = new DiplomacyService(_dipCfg, mem);
                var resolver = new CombatResolver(_rules);
                resolver.AttachDiplomacy(enabledDip, () => heroes, () => 1, () => 1);
                heroes[1].Wallet.AddVCoin(10);
                heroes[1].Wallet.ResetSectionCoin(10);
                enabledDip.State.WantedList.Add(new WantedEntry { AiId = 0, DisplayName = "Bíp", RemainingRounds = 2, BountyCoin = _dipCfg.WantedKillRewardCoin });
                heroes[0].ApplyRawHpDamage(heroes[0].CurrentHp - 1);
                resolver.DealDamage(heroes[1], heroes[0], 50f, new System.Random(3), armorPierce: 1f, canCrit: false);

                Assert.AreEqual(10 + _dipCfg.WantedKillRewardCoin, heroes[1].Wallet.Coin);
                Assert.AreEqual(10, heroes[1].Wallet.VCoin, "Wanted bounty must never alter VCoin.");
                heroes[1].Wallet.ResetSectionCoin(db.Economy.StartingCoinPerSection);
                Assert.AreEqual(db.Economy.StartingCoinPerSection, heroes[1].Wallet.Coin);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(disabledCfg);
            }
        }

        private static string RunDeterministicDiplomacyTrace(
            GameDatabaseConfig db, DiplomacyConfigSO dipCfg, IntentConfigSO intentCfg, int seed)
        {
            var mem = new AIMemoryStore(db.Personalities, loadFromDisk: false);
            var dip = new DiplomacyService(dipCfg, mem);
            var heroes = Build4Heroes(db);
            var eval = new CpuUtilityEvaluator();
            var ruleProv = new RuleBasedIntentProvider();
            var resolver = new CombatResolver(db.Rules);
            resolver.AttachDiplomacy(dip, () => heroes, () => 1, () => 1);
            var rng = new System.Random(seed);

            var agents = new List<AIAgent>(4);
            for (int i = 0; i < 4; i++)
            {
                heroes[i].RoundWins = i == 1 ? 1 : 0;
                agents.Add(new AIAgent(db.Personalities[i], heroes[i], mem.GetProfile(i), eval));
            }
            var slots = new List<KnownAiSlot> { new(0, "Bíp", true), new(1, "Cọc", true), new(2, "Mưu", true), new(3, "Keo", true) };
            for (int i = 0; i < 4; i++)
            {
                var ctx = new IntentContext
                {
                    SectionNumber = 1, RoundNumber = 2, AllAgents = agents, KnownSlots = slots,
                    Config = intentCfg, Rng = new System.Random(rng.Next()), IncludeDiplomacySchema = true
                };
                agents[i].ApplyStrategicIntent(ruleProv.BuildDeterministicIntent(agents[i], ctx), intentCfg);
            }

            var trace = new List<string>();
            Action<DiplomacyPactChangedEvent> onP = e => trace.Add($"P:{e.Type}:{e.AiA}-{e.AiB}:{e.Status}");
            Action<DiplomacyBetrayalEvent> onB = e => trace.Add($"B:{e.BetrayerAiId}->{e.VictimAiId}:{e.BrokenPactType}");
            EventBus.Instance.Subscribe(onP);
            EventBus.Instance.Subscribe(onB);
            try
            {
                int[] order = TurnOrderRoller.RollTurnOrder(heroes, rng, out _);
                ProposalResolver.RunPreCombatDiplomacyWindow(dip, order, agents, heroes, rng, postChat: false);
                int idx = 0;
                for (int t = 0; t < 24; t++)
                {
                    int alive = 0;
                    for (int k = 0; k < 4; k++) if (heroes[k].IsAlive) alive++;
                    if (alive <= 1) break;
                    var actor = heroes[order[idx++ % order.Length]];
                    if (!actor.IsAlive) continue;
                    dip.TickActorTurnStart(actor.AiId, heroes);
                    ProposalResolver.TryRunTurnStartProposal(dip, agents[actor.AiId], agents, heroes, t, rng, postChat: false);
                    var cmd = agents[actor.AiId].ChooseCombatAction(heroes, rng, dip);
                    if (cmd != null) actor.Behavior.ExecuteAction(actor, cmd, heroes, resolver, rng);
                }
                dip.OnRoundEnded();
            }
            finally
            {
                EventBus.Instance.Unsubscribe(onP);
                EventBus.Instance.Unsubscribe(onB);
            }
            return string.Join("|", trace);
        }
    }
}
