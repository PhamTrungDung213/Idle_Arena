using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.Combat;
using AIArena.Data;
using AIArena.Economy;
using AIArena.StateMachine;
using NUnit.Framework;
using UnityEngine;

namespace AIArena.Tests
{
    public sealed class StrategicIntentTests
    {
        private IntentConfigSO _intentCfg;

        [SetUp]
        public void SetUp()
        {
            _intentCfg = ScriptableObject.CreateInstance<IntentConfigSO>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_intentCfg != null) UnityEngine.Object.DestroyImmediate(_intentCfg);
        }

        private static List<KnownAiSlot> CreateStandardSlots(bool keoAlive = true) => new()
        {
            new KnownAiSlot(0, "Bíp", true),
            new KnownAiSlot(1, "Cọc", true),
            new KnownAiSlot(2, "Mưu", true),
            new KnownAiSlot(3, "Keo", keoAlive)
        };

        // 1. Validator: clean JSON, malformed JSON, markdown code fence, Gemini thought part,
        //    out-of-range clamping, NaN/Infinity -> 0, unknown/self/eliminated target drop, string truncation, unknown fields ignored.
        [Test]
        public void IntentValidator_ParsesCleanFencedAndThoughtJson_ClampsAndDropsInvalidEntries()
        {
            var slots = CreateStandardSlots(keoAlive: false); // Keo eliminated!

            // A) Clean JSON + unknown extra field + Vietnamese diacritic-insensitive names + self/unknown/dead targets + out-of-range numbers
            string longPub = new string('A', 200);
            string longThought = new string('B', 240);
            string longPlan = new string('C', 140);

            string fencedRaw =
                "Đây là kế hoạch của tôi:\n```json\n" +
                "{\n" +
                "  \"version\": 99,\n" +
                "  \"unknown_hack_field\": \"rm -rf /\",\n" +
                "  \"targets\": [\n" +
                "    { \"name\": \"coc\", \"priority\": 3.5 },\n" +
                "    { \"name\": \"Bíp\", \"priority\": 0.9 },\n" +
                "    { \"name\": \"Keo\", \"priority\": 0.8 },\n" +
                "    { \"name\": \"NguoiLa\", \"priority\": 0.7 },\n" +
                "    { \"name\": \"MUU\", \"priority\": -2.4 }\n" +
                "  ],\n" +
                "  \"aggression\": 1.8,\n" +
                "  \"caution\": -0.5,\n" +
                "  \"greed\": 0.65,\n" +
                "  \"trust\": [\n" +
                "    { \"name\": \"Mưu\", \"delta\": 1.9 },\n" +
                "    { \"name\": \"Bíp\", \"delta\": 0.4 },\n" +
                "    { \"name\": \"Keo\", \"delta\": -0.4 }\n" +
                "  ],\n" +
                "  \"bluff\": true,\n" +
                $"  \"public_line\": \"{longPub}\\n\\t!\",\n" +
                $"  \"inner_thought\": \"{longThought}\",\n" +
                $"  \"plan_summary\": \"{longPlan}\"\n" +
                "}\n```";

            StrategicIntent parsed = IntentValidator.ParseAndValidate(fencedRaw, selfAiId: 0, slots, _intentCfg, IntentSource.Llm);
            Assert.IsNotNull(parsed);
            Assert.AreEqual(1, parsed.version);
            Assert.AreEqual(IntentSource.Llm, parsed.Source);
            Assert.AreEqual(2, parsed.targets.Count, "Self (Bíp), eliminated (Keo), and unknown (NguoiLa) must be dropped.");
            Assert.AreEqual(1, parsed.targets[0].targetAiId);
            Assert.AreEqual("Cọc", parsed.targets[0].name);
            Assert.AreEqual(1.0f, parsed.targets[0].priority, 0.001f, "Priority > 1 must be clamped to 1.");
            Assert.AreEqual(2, parsed.targets[1].targetAiId);
            Assert.AreEqual(-1.0f, parsed.targets[1].priority, 0.001f, "Priority < -1 must be clamped to -1.");
            Assert.AreEqual(1.0f, parsed.aggression, 0.001f);
            Assert.AreEqual(0.0f, parsed.caution, 0.001f);
            Assert.AreEqual(0.65f, parsed.greed, 0.001f);
            Assert.AreEqual(1, parsed.trust.Count);
            Assert.AreEqual(2, parsed.trust[0].targetAiId);
            Assert.AreEqual(0.5f, parsed.trust[0].delta, 0.001f, "Trust delta must be clamped to [-0.5, 0.5].");
            Assert.IsTrue(parsed.bluff);
            Assert.LessOrEqual(parsed.public_line.Length, _intentCfg.MaxPublicLineChars);
            Assert.LessOrEqual(parsed.inner_thought.Length, _intentCfg.MaxInnerThoughtChars);
            Assert.LessOrEqual(parsed.plan_summary.Length, _intentCfg.MaxPlanSummaryChars);
            Assert.IsFalse(parsed.public_line.Contains("\n") || parsed.public_line.Contains("\t"), "Control chars must be stripped.");

            // B) Gemini wrapper containing thought=true part before real JSON
            string geminiWrapped =
                "{\"candidates\":[{\"content\":{\"parts\":[" +
                "{\"text\":\"Suy nghĩ nội bộ không hợp lệ...\",\"thought\":true}," +
                "{\"text\":\"{\\\"version\\\":1,\\\"targets\\\":[{\\\"name\\\":\\\"Cọc\\\",\\\"priority\\\":0.7}],\\\"aggression\\\":0.8,\\\"caution\\\":0.2,\\\"greed\\\":0.3,\\\"bluff\\\":false,\\\"public_line\\\":\\\"Tính sổ thôi!\\\",\\\"inner_thought\\\":\\\"Nhắm Cọc.\\\",\\\"plan_summary\\\":\\\"Dồn Cọc.\\\"}\"}" +
                "]}}]}";
            StrategicIntent fromGemini = IntentValidator.ParseAndValidate(geminiWrapped, selfAiId: 0, slots, _intentCfg, IntentSource.Llm);
            Assert.IsNotNull(fromGemini);
            Assert.AreEqual(1, fromGemini.targets.Count);
            Assert.AreEqual(1, fromGemini.targets[0].targetAiId);
            Assert.AreEqual("Tính sổ thôi!", fromGemini.public_line);

            // C) Malformed / garbage JSON returns null without throwing
            Assert.IsNull(IntentValidator.ParseAndValidate("not json at all {{{", 0, slots, _intentCfg));
            Assert.IsNull(IntentValidator.ParseAndValidate("", 0, slots, _intentCfg));

            // D) NaN and Infinity replaced with 0 cleanly
            var nanIntent = new StrategicIntent
            {
                aggression = float.NaN,
                caution = float.PositiveInfinity,
                greed = float.NegativeInfinity,
                targets = new List<IntentTargetEntry> { new() { name = "Cọc", priority = float.NaN } }
            };
            IntentValidator.SanitizeInPlace(nanIntent, 0, slots, _intentCfg);
            Assert.AreEqual(0f, nanIntent.aggression, 0.0001f);
            Assert.AreEqual(0f, nanIntent.caution, 0.0001f);
            Assert.AreEqual(0f, nanIntent.greed, 0.0001f);
            Assert.AreEqual(0f, nanIntent.targets[0].priority, 0.0001f);
        }

        // 2. Modifiers: positive priority raises target pick rate, negative lowers it,
        //    total bias strictly <= MaxIntentInfluence, and illegal actions can NEVER be picked.
        [Test]
        public void IntentModifiers_BiasesTargetWithinMaxInfluence_AndNeverAllowsIllegalAction()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            var eval = new CpuUtilityEvaluator();

            var warCfg = db.GetClassConfig(HeroClassType.Warrior);
            var arcCfg = db.GetClassConfig(HeroClassType.Archer);
            var palCfg = db.GetClassConfig(HeroClassType.Paladin);

            // Setup 3 symmetric alive opponents (1, 2) + 1 dead opponent (3)
            var actorHero = new HeroUnit(0, "Bíp", new CurrencyWallet(0), new HeroInventory(0, 4));
            HeroFactory.ConfigureHeroClass(actorHero, warCfg);
            actorHero.PrepareForRound();

            var target1 = new HeroUnit(1, "Cọc", new CurrencyWallet(1), new HeroInventory(1, 4));
            HeroFactory.ConfigureHeroClass(target1, arcCfg);
            target1.PrepareForRound();

            var target2 = new HeroUnit(2, "Mưu", new CurrencyWallet(2), new HeroInventory(2, 4));
            HeroFactory.ConfigureHeroClass(target2, arcCfg);
            target2.PrepareForRound();

            var deadTarget = new HeroUnit(3, "Keo", new CurrencyWallet(3), new HeroInventory(3, 4));
            HeroFactory.ConfigureHeroClass(deadTarget, palCfg);
            deadTarget.PrepareForRound();
            deadTarget.ApplyRawHpDamage(9999); // Eliminated!
            Assert.IsFalse(deadTarget.IsAlive);

            var allUnits = new List<HeroUnit> { actorHero, target1, target2, deadTarget };
            var agent = new AIAgent(db.Personalities[0], actorHero, new AiPersistentProfile { AiId = 0 }, eval);

            // Intent strongly favors target 1 (+1.0), strongly avoids target 2 (-1.0), and illegally mentions dead target 3 (+1.0)!
            var intent = new StrategicIntent
            {
                Source = IntentSource.Llm,
                aggression = 1.0f,
                caution = 0.0f,
                targets = new List<IntentTargetEntry>
                {
                    new() { name = "Cọc", targetAiId = 1, priority = 1.0f },
                    new() { name = "Mưu", targetAiId = 2, priority = -1.0f },
                    new() { name = "Keo", targetAiId = 3, priority = 1.0f }
                }
            };
            _intentCfg.MaxIntentInfluence = 10f;
            _intentCfg.TargetBiasScale = 12f;
            _intentCfg.AggressionBiasScale = 8f;
            agent.ApplyStrategicIntent(intent, _intentCfg);

            // Verify strict clamping to ±MaxIntentInfluence
            float bias1 = agent.ActiveModifiers.GetCombinedCombatBias(0, 1, CombatActionType.BasicAttack);
            float bias2 = agent.ActiveModifiers.GetCombinedCombatBias(0, 2, CombatActionType.BasicAttack);
            Assert.LessOrEqual(Mathf.Abs(bias1), _intentCfg.MaxIntentInfluence + 0.0001f);
            Assert.LessOrEqual(Mathf.Abs(bias2), _intentCfg.MaxIntentInfluence + 0.0001f);
            Assert.Greater(bias1, 0f);
            Assert.Less(bias2, 0f);

            // Run 50 choices: must overwhelmingly pick target 1 over target 2, and NEVER pick dead target 3!
            int picks1 = 0, picks2 = 0, picksDead = 0;
            var rng = new System.Random(123);
            for (int i = 0; i < 50; i++)
            {
                var cmd = agent.ChooseCombatAction(allUnits, rng);
                Assert.IsNotNull(cmd);
                int tid = cmd.TargetAiIds[0];
                if (tid == 1) picks1++;
                else if (tid == 2) picks2++;
                else if (tid == 3) picksDead++;
            }

            Assert.AreEqual(0, picksDead, "Intent must NEVER allow targeting an eliminated hero.");
            Assert.Greater(picks1, 40, $"Expected positive priority target 1 to dominate picks (got {picks1} vs {picks2}).");
        }

        // 3. Determinism: RuleBasedIntentProvider with identical state + identical seed produces identical intent.
        [Test]
        public void RuleBasedIntentProvider_IsDeterministicForSameStateAndSeed()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            var provider = new RuleBasedIntentProvider();

            var agents = BuildSimAgents(db, new CpuUtilityEvaluator());
            agents[0].Memory.GetOrCreateOpponent(1).TimesBetrayedMe = 2;
            agents[0].Memory.GetOrCreateOpponent(1).TrustScore = -0.6f;

            IntentContext MakeCtx() => new()
            {
                SectionNumber = 2,
                RoundNumber = 2,
                RoundsToWinSection = 3,
                AllAgents = agents,
                KnownSlots = CreateStandardSlots(true),
                Config = _intentCfg,
                Rng = new System.Random(777),
                OfflineDialogueBank = db.DialogueBank
            };

            StrategicIntent a = provider.BuildDeterministicIntent(agents[0], MakeCtx());
            StrategicIntent b = provider.BuildDeterministicIntent(agents[0], MakeCtx());

            Assert.AreEqual(JsonUtility.ToJson(a), JsonUtility.ToJson(b),
                "RuleBasedIntentProvider must be 100% deterministic for identical state and RNG seed.");
            Assert.Greater(a.GetPriorityForTarget(1), a.GetPriorityForTarget(2),
                "Betrayer Cọc (AiId=1) must receive higher target priority than neutral Mưu.");
        }

        private sealed class FakeCompleter : IRawLlmCompleter
        {
            private readonly Func<CancellationToken, Task<string>> _handler;
            public bool IsLlmAvailable { get; set; } = true;
            public FakeCompleter(Func<CancellationToken, Task<string>> handler) => _handler = handler;
            public Task<string> CompleteRawPromptAsync(string prompt, float timeoutSeconds, float temperature, int maxTokens, CancellationToken ct)
                => _handler(ct);
        }

        // 4. Fallback: LLM timeout, garbage JSON, and thrown exception all fall back cleanly to RuleBased without hanging.
        [Test]
        public void LlmIntentProvider_FallsBackToRuleBasedOnTimeoutGarbageAndException()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            var agents = BuildSimAgents(db, new CpuUtilityEvaluator());
            var ruleFallback = new RuleBasedIntentProvider();
            _intentCfg.IntentTimeoutSeconds = 2f; // Minimum clamped timeout for test

            IntentContext MakeCtx() => new()
            {
                SectionNumber = 1,
                RoundNumber = 1,
                AllAgents = agents,
                KnownSlots = CreateStandardSlots(true),
                Config = _intentCfg,
                Rng = new System.Random(42)
            };

            // Case 1: Garbage output -> RuleBased fallback
            var garbageProvider = new LlmIntentProvider(new FakeCompleter(_ => Task.FromResult("<<<not json>>>")), ruleFallback);
            StrategicIntent r1 = garbageProvider.RequestIntentAsync(agents[0], MakeCtx(), CancellationToken.None).GetAwaiter().GetResult();
            Assert.IsNotNull(r1);
            Assert.AreEqual(IntentSource.RuleBased, r1.Source);

            // Case 2: Exception thrown -> RuleBased fallback without rethrowing
            var errorProvider = new LlmIntentProvider(new FakeCompleter(_ => Task.FromException<string>(new InvalidOperationException("HTTP 503"))), ruleFallback);
            StrategicIntent r2 = errorProvider.RequestIntentAsync(agents[0], MakeCtx(), CancellationToken.None).GetAwaiter().GetResult();
            Assert.IsNotNull(r2);
            Assert.AreEqual(IntentSource.RuleBased, r2.Source);

            // Case 3: Cancelled / timed out -> RuleBased fallback immediately
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var slowProvider = new LlmIntentProvider(new FakeCompleter(async ct => { await Task.Delay(5000, ct); return "{}"; }), ruleFallback);
            StrategicIntent r3 = slowProvider.RequestIntentAsync(agents[0], MakeCtx(), cts.Token).GetAwaiter().GetResult();
            Assert.IsNotNull(r3);
            Assert.AreEqual(IntentSource.RuleBased, r3.Source);

            // Case 4: Valid LLM JSON -> Source == IntentSource.Llm!
            const string validJson = "{\"version\":1,\"targets\":[{\"name\":\"Mưu\",\"priority\":0.85}],\"aggression\":0.75,\"caution\":0.25,\"greed\":0.30,\"bluff\":false,\"public_line\":\"Mưu cẩn thận nhé.\",\"inner_thought\":\"Hạ Mưu trước.\",\"plan_summary\":\"Dồn Mưu sớm.\"}";
            var okProvider = new LlmIntentProvider(new FakeCompleter(_ => Task.FromResult(validJson)), ruleFallback);
            StrategicIntent r4 = okProvider.RequestIntentAsync(agents[0], MakeCtx(), CancellationToken.None).GetAwaiter().GetResult();
            Assert.IsNotNull(r4);
            Assert.AreEqual(IntentSource.Llm, r4.Source);
            Assert.AreEqual("Dồn Mưu sớm.", r4.plan_summary);
            Assert.AreEqual(0.85f, r4.GetPriorityForTarget(2), 0.001f);
        }

        // 5. Hot-swap: switching AI backend mode mid-request cancels in-flight cleanly without errors or memory loss.
        [Test]
        public void IntentScheduler_HotSwapCancelsInFlightWithoutErrorsOrMemoryLoss()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            var chatGo = new GameObject("_TestHotSwapChat");
            var chat = chatGo.AddComponent<AIArena.Chat.ChatManager>();
            chat.Initialize(db.DialogueBank, db.Ollama, DialogueBackendMode.LocalModel);

            var memStore = new AIMemoryStore(db.Personalities, loadFromDisk: false);
            memStore.RecordTradeEpisode(0, 2, "Mưu", "Kiếm Lửa", true, false, false, false, 1);
            int coreBefore = memStore.GetProfile(0).CoreMilestones.Count;

            var scheduler = new IntentScheduler();
            using var cts = new CancellationTokenSource();
            var tcs = new TaskCompletionSource<string>();
            var slowProvider = new LlmIntentProvider(
                new FakeCompleter(async ct =>
                {
                    using (ct.Register(() => tcs.TrySetCanceled(ct)))
                    {
                        return await tcs.Task;
                    }
                }),
                scheduler.RuleProvider);

            var agents = BuildSimAgents(db, new CpuUtilityEvaluator());
            var ctx = new IntentContext
            {
                SectionNumber = 1,
                RoundNumber = 1,
                AllAgents = agents,
                KnownSlots = CreateStandardSlots(true),
                Config = _intentCfg,
                Rng = new System.Random(10)
            };

            Task<StrategicIntent> inFlight = slowProvider.RequestIntentAsync(agents[0], ctx, cts.Token);

            // Simulate user hot-swapping from LocalModel -> OfflineVietnamese mid-flight!
            cts.Cancel();
            chat.SetDialogueBackend(DialogueBackendMode.OfflineVietnamese);
            scheduler.CancelInFlightRequests();

            StrategicIntent resolved = inFlight.GetAwaiter().GetResult();
            Assert.IsNotNull(resolved);
            Assert.AreEqual(IntentSource.RuleBased, resolved.Source, "Hot-swap mid-request must cleanly fall back to RuleBased.");
            Assert.AreEqual(DialogueBackendMode.OfflineVietnamese, chat.ActiveBackendMode);
            Assert.AreEqual(coreBefore, memStore.GetProfile(0).CoreMilestones.Count, "Hot-swap must never lose AI memory.");

            scheduler.Dispose();
            UnityEngine.Object.DestroyImmediate(chatGo);
        }

        // 6. 120-Round FFA Simulation with RuleBased Intent enabled:
        //    - All 4 classes remain within existing balance bounds [12%, 42%]
        //    - Target distribution with intent ON differs significantly from intent OFF!
        [Test]
        public void FourClassBalance_WithRuleBasedIntent_RemainsBalanced_AndShiftsTargetDistribution()
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("t:GameDatabaseConfig");
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            var intentCfg = db.IntentConfig != null ? db.IntentConfig : _intentCfg;

            var winsOn = Run120RoundSim(db, intentCfg, enableIntent: true, out int[,] attacksOn);
            Run120RoundSim(db, intentCfg, enableIntent: false, out int[,] attacksOff);

            const int totalRounds = 120;
            Debug.Log($"[Part 1 Balance 120-Round FFA + Intent] " +
                      $"Warrior={winsOn[HeroClassType.Warrior]} ({winsOn[HeroClassType.Warrior] * 100f / totalRounds:0.0}%), " +
                      $"Mage={winsOn[HeroClassType.Mage]} ({winsOn[HeroClassType.Mage] * 100f / totalRounds:0.0}%), " +
                      $"Archer={winsOn[HeroClassType.Archer]} ({winsOn[HeroClassType.Archer] * 100f / totalRounds:0.0}%), " +
                      $"Paladin={winsOn[HeroClassType.Paladin]} ({winsOn[HeroClassType.Paladin] * 100f / totalRounds:0.0}%)");

            foreach (var kv in winsOn)
            {
                float rate = kv.Value / (float)totalRounds;
                Assert.GreaterOrEqual(rate, 0.12f, $"{kv.Key} too weak with StrategicIntent ({rate:P1}).");
                Assert.LessOrEqual(rate, 0.42f, $"{kv.Key} too dominant with StrategicIntent ({rate:P1}).");
            }

            // Prove statistically meaningful shift in target selection when StrategicIntent is active!
            // With persistent grudges (Bíp vs Cọc betrayal & Mưu vs Keo), total L1 shift across attacker->target pairs must be significant.
            int totalL1Diff = 0;
            int totalAttacksOn = 0;
            for (int a = 0; a < 4; a++)
            for (int t = 0; t < 4; t++)
            {
                if (a == t) continue;
                totalL1Diff += Math.Abs(attacksOn[a, t] - attacksOff[a, t]);
                totalAttacksOn += attacksOn[a, t];
            }

            float shiftRatio = totalAttacksOn > 0 ? totalL1Diff / (float)totalAttacksOn : 0f;
            Debug.Log($"[Part 1 Target Shift Proof] L1 attack diff={totalL1Diff} / {totalAttacksOn} attacks ({shiftRatio:P1}), Bíp->Cọc ON={attacksOn[0, 1]} vs OFF={attacksOff[0, 1]}");
            Assert.Greater(shiftRatio, 0.08f, $"StrategicIntent must measurably shift target distribution (got {shiftRatio:P1}).");
            Assert.Greater(attacksOn[0, 1], attacksOff[0, 1], "Grudge-driven intent must increase Bíp's focus on betrayer Cọc.");
        }

        // 7. Persistence: ActiveIntent serializes and restores cleanly inside SectionProgressSaveData.
        [Test]
        public void IntentPersistence_SavesAndRestoresActiveIntentMidSection()
        {
            const string testFile = "_test_intent_progress.json";
            try
            {
                var origIntent = new StrategicIntent
                {
                    version = 1,
                    Source = IntentSource.Llm,
                    LatencyMs = 420,
                    RoundNumber = 2,
                    DecayFactor = 0.84f,
                    aggression = 0.78f,
                    caution = 0.22f,
                    greed = 0.60f,
                    bluff = true,
                    public_line = "Hòa bình nhé Cọc!",
                    inner_thought = "Đánh úp Cọc khi hắn mất cảnh giác.",
                    plan_summary = "Dồn Cọc sớm, tích Coin.",
                    targets = new List<IntentTargetEntry> { new() { name = "Cọc", targetAiId = 1, priority = 0.85f } },
                    trust = new List<IntentTrustEntry> { new() { name = "Mưu", targetAiId = 2, delta = 0.25f } }
                };

                var snap = new SectionProgressSaveData
                {
                    HasActiveSection = true,
                    SectionNumber = 4,
                    RoundNumber = 2,
                    CurrentPhase = GamePhaseType.Combat
                };
                snap.Heroes.Add(new HeroProgressSnapshot
                {
                    AiId = 0,
                    AssignedClass = HeroClassType.Warrior,
                    ActiveIntentJson = JsonUtility.ToJson(origIntent)
                });

                Assert.IsTrue(AIArena.Core.SaveSystem.Save(testFile, snap));
                var loaded = AIArena.Core.SaveSystem.LoadOrCreate<SectionProgressSaveData>(testFile);
                Assert.AreEqual(1, loaded.Heroes.Count);
                Assert.IsFalse(string.IsNullOrEmpty(loaded.Heroes[0].ActiveIntentJson));

                var restored = JsonUtility.FromJson<StrategicIntent>(loaded.Heroes[0].ActiveIntentJson);
                Assert.IsNotNull(restored);
                Assert.AreEqual(IntentSource.Llm, restored.Source);
                Assert.AreEqual("Dồn Cọc sớm, tích Coin.", restored.plan_summary);
                Assert.IsTrue(restored.bluff);
                Assert.AreEqual(0.84f, restored.DecayFactor, 0.001f);
                Assert.AreEqual(0.85f, restored.GetPriorityForTarget(1), 0.001f);
                Assert.AreEqual(0.25f, restored.GetTrustDeltaForTarget(2), 0.001f);

                var mods = IntentModifiers.FromIntent(restored, _intentCfg);
                Assert.IsTrue(mods.IsActive);
                Assert.AreEqual(1, mods.PrimaryTargetAiId);
                Assert.AreEqual(0.84f, mods.DecayFactor, 0.001f);
            }
            finally
            {
                AIArena.Core.SaveSystem.Delete(testFile);
            }
        }

        private static List<AIAgent> BuildSimAgents(GameDatabaseConfig db, ITacticalEvaluator eval)
        {
            var classes = new[] { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            var agents = new List<AIAgent>(4);
            for (int i = 0; i < 4; i++)
            {
                var p = db.Personalities[i];
                var hero = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                HeroFactory.ConfigureHeroClass(hero, db.GetClassConfig(classes[i]));
                hero.PrepareForRound();
                agents.Add(new AIAgent(p, hero, new AiPersistentProfile { AiId = i }, eval));
            }
            return agents;
        }

        private static Dictionary<HeroClassType, int> Run120RoundSim(
            GameDatabaseConfig db, IntentConfigSO intentCfg, bool enableIntent, out int[,] attacks)
        {
            var simResolver = new CombatResolver(db.Rules);
            var evaluator = new CpuUtilityEvaluator();
            var ruleProvider = new RuleBasedIntentProvider();
            var rng = new System.Random(2026);

            var classes = new[] { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            var wins = new Dictionary<HeroClassType, int>
            {
                [HeroClassType.Warrior] = 0,
                [HeroClassType.Mage] = 0,
                [HeroClassType.Archer] = 0,
                [HeroClassType.Paladin] = 0
            };
            attacks = new int[4, 4];

            const int totalRounds = 120;
            for (int r = 0; r < totalRounds; r++)
            {
                var agents = new List<AIAgent>(4);
                var heroes = new List<HeroUnit>(4);
                for (int i = 0; i < 4; i++)
                {
                    var p = db.Personalities[i];
                    var cls = classes[(i + r) % 4];
                    var hero = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                    HeroFactory.ConfigureHeroClass(hero, db.GetClassConfig(cls));
                    hero.PrepareForRound();
                    var prof = new AiPersistentProfile { AiId = i };
                    // Give Bíp (0) a real grudge against Cọc (1) and friendliness toward Keo (3) to test target shift!
                    if (i == 0)
                    {
                        prof.GetOrCreateOpponent(1).TimesBetrayedMe = 2;
                        prof.GetOrCreateOpponent(1).TrustScore = -0.65f;
                        prof.GetOrCreateOpponent(3).TrustScore = 0.70f;
                    }
                    heroes.Add(hero);
                    agents.Add(new AIAgent(p, hero, prof, evaluator));
                }

                if (enableIntent)
                {
                    var slots = CreateStandardSlots(true);
                    for (int i = 0; i < 4; i++)
                    {
                        var ctx = new IntentContext
                        {
                            SectionNumber = 1 + (r / 4),
                            RoundNumber = 1 + (r % 4),
                            AllAgents = agents,
                            KnownSlots = slots,
                            Config = intentCfg,
                            Rng = new System.Random(rng.Next())
                        };
                        var intent = ruleProvider.BuildDeterministicIntent(agents[i], ctx);
                        agents[i].ApplyStrategicIntent(intent, intentCfg);
                    }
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
                    if (cmd != null)
                    {
                        if (cmd.ActionType != CombatActionType.PaladinRaiseShield &&
                            cmd.ActionType != CombatActionType.MageHealTarget &&
                            cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0)
                        {
                            int tid = cmd.TargetAiIds[0];
                            if (tid >= 0 && tid < 4 && tid != actor.AiId) attacks[actor.AiId, tid]++;
                        }
                        actor.Behavior.ExecuteAction(actor, cmd, heroes, simResolver, rng);
                        ag.DecayIntentForTurn(intentCfg);
                    }

                    if (actor.ClassType == HeroClassType.Mage && actor.IsAlive && MageBehavior.CanCastFollowUpSkill(actor))
                    {
                        var follow = ag.ChooseFollowUpCombatAction(heroes, rng);
                        if (follow != null) actor.Behavior.ExecuteAction(actor, follow, heroes, simResolver, rng);
                    }
                }
            }

            return wins;
        }
    }
}
