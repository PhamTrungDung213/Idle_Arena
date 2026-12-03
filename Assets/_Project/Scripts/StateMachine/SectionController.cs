using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.AI.OpponentModel;
using AIArena.Chat;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Drama;
using AIArena.Economy;
using AIArena.Seasons;
using AIArena.UI;
using UnityEngine;

namespace AIArena.StateMachine
{
    /// <summary>
    /// Top-level coordinator owning the 4 AI agents, Section/Round counters, services,
    /// and the 4-phase Finite State Machine. Delegates phase logic cleanly to dedicated IState classes.
    /// </summary>
    public sealed class SectionController : MonoSingleton<SectionController>
    {
        [SerializeField] private GameDatabaseConfig _database;
        [SerializeField] private ComputeShader _combatRolloutCompute;

        private readonly StateMachine _fsm = new();
        private readonly List<AIAgent> _agents = new(4);
        private readonly List<HeroUnit> _heroes = new(4);
        private readonly System.Random _rng = new();

        public const string ProgressSaveFileName = SectionPersistenceService.ProgressSaveFileName;

        private readonly SectionPersistenceService _persistence = new();
        private GpuMonteCarloEvaluator _tacticalEvaluator;
        private Phase1HeroSelectState _phase1;
        private Phase2EquipTradeState _phase2;
        private Phase3CombatState _phase3;
        private Phase4SectionEndState _phase4;
        private float _autoSaveTimer;
        private float _chronicleFlushTimer;
        private float _idleReflectionTimer = 9f;

        public GameDatabaseConfig Database => _database;
        public IReadOnlyList<AIAgent> Agents => _agents;
        public IReadOnlyList<HeroUnit> Heroes => _heroes;
        public AIMemoryStore MemoryStore { get; private set; }
        public AIChronicleStore ChronicleStore { get; private set; }
        public WeaponDropService DropService { get; private set; }
        public ShopService ShopService { get; private set; }
        public TradeService TradeService { get; private set; }
        public CombatResolver CombatResolver { get; private set; }
        public IntentScheduler IntentScheduler { get; private set; }
        public DiplomacyService DiplomacyService { get; private set; }
        public OpponentModelService OpponentModelService { get; private set; }
        public HighlightAndDramaService DramaService { get; private set; }
        public CommentaryService CommentaryService { get; private set; }
        public RuleModifierService RuleModifierService { get; private set; }
        public SeasonDirector SeasonDirector { get; private set; }
        public System.Random Rng => _rng;
        public ITacticalEvaluator TacticalEvaluator => _tacticalEvaluator;

        public int SectionNumber { get; private set; }
        public int RoundNumber { get; private set; }
        public int LastSectionWinnerAiId { get; private set; } = -1;
        public GamePhaseType CurrentPhase { get; private set; } = GamePhaseType.None;
        public float SimulationSpeed { get; private set; } = 1f;
        public bool AutoShortenPhase2 { get; set; } = true;
        public bool IsInitialized { get; private set; }

        public void Initialize(GameDatabaseConfig database, ComputeShader computeShader, UserSettingsData settings)
        {
            _database = database != null ? database : _database;
            _combatRolloutCompute = computeShader != null ? computeShader : _combatRolloutCompute;

            if (_database == null)
            {
                Debug.LogError("[SectionController] GameDatabaseConfig is missing!");
                return;
            }

            SimulationSpeed = settings != null ? Mathf.Clamp(settings.SimulationSpeed, 0.5f, 10f) : 1f;
            AutoShortenPhase2 = settings != null ? settings.AutoShortenPhase2 : _database.Rules.AutoShortenPhase2WhenAllReady;

            ChronicleStore = new AIChronicleStore(loadExisting: true)
            {
                Enabled = settings == null || settings.SaveChatToChronicle
            };
            MemoryStore = new AIMemoryStore(_database.Personalities, loadFromDisk: true);
            MemoryStore.AttachChronicle(ChronicleStore);
            SectionNumber = Mathf.Max(0, MemoryStore.LastSectionNumber);

            if (ChatManager.HasInstance)
            {
                ChatManager.Instance.AttachChronicle(ChronicleStore);
                ChatManager.Instance.RestoreRecentHistoryFromChronicle(40);
            }

            RuleModifierService = new RuleModifierService(_database.SeasonConfig);
            SeasonDirector = new SeasonDirector(_database.SeasonConfig, RuleModifierService, MemoryStore, ChronicleStore, EventBus.Instance);

            DropService = new WeaponDropService(_database.Weapons, _database.Economy);
            DropService.AttachRuleModifiers(RuleModifierService);
            ShopService = new ShopService(_database.Economy, DropService, _database.Consumables);
            ShopService.AttachRuleModifiers(RuleModifierService);
            TradeService = new TradeService();
            CombatResolver = new CombatResolver(_database.Rules);
            CombatResolver.AttachRuleModifiers(RuleModifierService);
            DiplomacyService = new DiplomacyService(_database.DiplomacyConfig, MemoryStore);
            DiplomacyService.AttachRuleModifiers(RuleModifierService);
            CombatResolver.AttachDiplomacy(DiplomacyService, () => _heroes, () => SectionNumber, () => RoundNumber);

            AIInspectorView.SeasonBadgesProvider = aiId =>
                SeasonDirector != null ? SeasonDirector.FormatBadgesForInspector(aiId) : string.Empty;

            OpponentModelService?.Dispose();
            OpponentModelService = new OpponentModelService(
                _database.OpponentModelConfig,
                MemoryStore,
                EventBus.Instance,
                unitsProvider: () => _heroes,
                diplomacyProvider: () => DiplomacyService,
                sectionProvider: () => SectionNumber,
                roundProvider: () => RoundNumber,
                innerThoughtEmitter: PostOpponentInsightThought);
            AIInspectorView.OpponentModelSectionProvider = aiId =>
                OpponentModelService != null ? OpponentModelService.FormatInspectorSection(aiId, _agents) : string.Empty;

            CommentaryService?.Dispose();
            DramaService?.Dispose();
            DramaService = new HighlightAndDramaService(
                _database.HighlightConfig,
                EventBus.Instance,
                MemoryStore,
                ChronicleStore,
                unitsProvider: () => _heroes,
                diplomacyProvider: () => DiplomacyService,
                sectionProvider: () => SectionNumber,
                roundProvider: () => RoundNumber);
            CommentaryService = new CommentaryService(_database.HighlightConfig, DramaService, EventBus.Instance);
            CommentaryService.OnCommentaryEmitted += OnCommentaryEmitted;
            AIInspectorView.RivalrySectionProvider = aiId =>
                DramaService != null ? DramaService.FormatRivalryInspectorSection(aiId, _agents) : string.Empty;

            _tacticalEvaluator?.Dispose();
            _tacticalEvaluator = new GpuMonteCarloEvaluator(_combatRolloutCompute);

            IntentScheduler?.Dispose();
            IntentScheduler = new IntentScheduler();
            SubscribeControllerEvents();

            BuildAgents();

            _phase1 = new Phase1HeroSelectState(this);
            _phase2 = new Phase2EquipTradeState(this);
            _phase3 = new Phase3CombatState(this);
            _phase4 = new Phase4SectionEndState(this);

            IsInitialized = true;

            // Attempt Mid-Section Resume if a saved snapshot exists in Documents/AIArenaIdle
            if (!TryResumeFromSnapshot())
            {
                StartNewSection();
            }
        }

        private void BuildAgents()
        {
            _agents.Clear();
            _heroes.Clear();

            int maxReserve = _database.Economy != null ? _database.Economy.MaxReserveWeaponSlots : 4;
            for (int i = 0; i < 4 && i < _database.Personalities.Count; i++)
            {
                AIPersonalityConfig p = _database.Personalities[i];
                AiPersistentProfile profile = MemoryStore.EnsureProfile(p);
                var wallet = new CurrencyWallet(p.AiId, profile.VCoin);
                var inventory = new HeroInventory(p.AiId, maxReserve);
                var hero = new HeroUnit(p.AiId, p.DisplayName, wallet, inventory);
                hero.AttachRuleModifiers(RuleModifierService);
                var agent = new AIAgent(p, hero, profile, _tacticalEvaluator);

                _agents.Add(agent);
                _heroes.Add(hero);
            }
        }

        private void Update()
        {
            if (!IsInitialized) return;
            float scaledDt = Time.deltaTime * SimulationSpeed;
            _fsm.Tick(scaledDt);
            CommentaryService?.Tick(Time.unscaledDeltaTime);

            // Periodic 10s batched flush for Tier 1 Chronicle (SSD-friendly, 0 frame hitch)
            _chronicleFlushTimer += Time.unscaledDeltaTime;
            if (_chronicleFlushTimer >= 10f)
            {
                _chronicleFlushTimer = 0f;
                ChronicleStore?.Flush();
            }

            // Periodic 15s auto-save to active storage folder so abrupt crashes never lose progress
            _autoSaveTimer += Time.unscaledDeltaTime;
            if (_autoSaveTimer >= 15f)
            {
                _autoSaveTimer = 0f;
                SaveAllProgressNow();
            }

            // Unscripted existential / self-reflective inner monologue beat (not tied to game mechanics!)
            _idleReflectionTimer -= Time.unscaledDeltaTime;
            if (_idleReflectionTimer <= 0f)
            {
                _idleReflectionTimer = Mathf.Lerp(12f, 20f, (float)_rng.NextDouble());
                TriggerIdleSelfReflection();
            }
        }

        private void TriggerIdleSelfReflection()
        {
            if (!ChatManager.HasInstance || _agents.Count == 0) return;
            AIAgent thinker = _agents[_rng.Next(_agents.Count)];
            AIAgent other = _agents.Count > 1 ? _agents[(thinker.AiId + 1 + _rng.Next(_agents.Count - 1)) % _agents.Count] : null;
            MemoryStore?.AdvanceSelfAwareness(thinker.AiId, 0.015f);

            var ctx = BuildDialogueContext(
                thinker,
                ChatIntentType.IdleReflection,
                target: other,
                allowSilence: true,
                thoughtOnly: true);

            ChatManager.Instance.PostGeneratedMessageAsync(
                ChatManager.PublicChannelId,
                ctx,
                thinker.Personality.ThemeColor);
        }

        /// <summary>
        /// Builds a rich, epistemically isolated DialogueContext containing ONLY the sender's own
        /// episodic memories, recent self-thoughts, awareness, emotion, and trust toward the target.
        /// </summary>
        public DialogueContext BuildDialogueContext(
            AIAgent sender,
            ChatIntentType intent,
            AIAgent target = null,
            bool isPrivate = false,
            string weaponName = null,
            string rarityName = null,
            string claimedRarityName = null,
            int damageAmount = 0,
            int roundWins = 0,
            int vcoin = 0,
            bool allowSilence = true,
            bool thoughtOnly = false)
        {
            var profile = sender.Memory;
            string subject = !string.IsNullOrEmpty(weaponName)
                ? weaponName
                : GetClassNameVi(sender.DraftedClass != HeroClassType.None ? sender.DraftedClass : sender.Hero.ClassType);
            string[] memSummaries = LocalMemoryRetriever.RetrieveRelevantMemories(
                profile,
                ChronicleStore,
                Mathf.Max(1, SectionNumber),
                target != null ? target.AiId : -1,
                target != null ? target.DisplayName : null,
                subject,
                maxResults: 4);

            string[] recentThoughts = null;
            if (profile.RecentThoughts != null && profile.RecentThoughts.Count > 0)
            {
                int count = Mathf.Min(2, profile.RecentThoughts.Count);
                recentThoughts = new string[count];
                for (int i = 0; i < count; i++)
                {
                    recentThoughts[i] = profile.RecentThoughts[profile.RecentThoughts.Count - count + i];
                }
            }

            float targetTrust = target != null ? profile.GetOrCreateOpponent(target.AiId).TrustScore : 0f;

            return new DialogueContext
            {
                SenderAiId = sender.AiId,
                SenderName = sender.DisplayName,
                SenderPersonality = sender.Personality.PersonalityType,
                CivilityMask = profile.CivilityMask,
                IsPrivateChannel = isPrivate,
                TargetName = target != null ? target.DisplayName : "mọi người",
                Intent = intent,
                Phase = CurrentPhase,
                ClassName = GetClassNameVi(sender.DraftedClass != HeroClassType.None ? sender.DraftedClass : sender.Hero.ClassType),
                TargetClassName = target != null ? GetClassNameVi(target.Hero.ClassType) : string.Empty,
                WeaponName = weaponName,
                RarityName = rarityName,
                ClaimedRarityName = claimedRarityName,
                DamageAmount = damageAmount,
                RoundWins = roundWins > 0 ? roundWins : sender.Hero.RoundWins,
                VCoin = vcoin > 0 ? vcoin : sender.Hero.Wallet.VCoin,
                SelfAwareness = profile.SelfAwareness,
                Emotion = profile.CurrentEmotion,
                SectionNumber = Mathf.Max(1, SectionNumber),
                TotalRoundsPlayed = profile.TotalRoundsPlayed,
                TargetTrustScore = targetTrust,
                RecentMemories = memSummaries,
                RecentSelfThoughts = recentThoughts,
                AllowSilence = allowSilence,
                ThoughtOnly = thoughtOnly
            };
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && IsInitialized)
            {
                SaveAllProgressNow();
            }
        }

        protected override void OnApplicationQuit()
        {
            if (IsInitialized)
            {
                SaveAllProgressNow();
            }
            base.OnApplicationQuit();
        }

        public void SaveAllProgressNow()
        {
            ChronicleStore?.Flush();
            _persistence.SaveAll(this, GetCurrentPhaseRemainingSeconds());
        }

        public string CreateManualBackupSnapshot()
        {
            ChronicleStore?.Flush();
            return _persistence.CreateManualBackup(this, GetCurrentPhaseRemainingSeconds());
        }

        public void ResetAllProgressAndMemory()
        {
            if (!IsInitialized) return;

            _fsm.Stop();
            _persistence.DeleteProgressSnapshot();
            ChronicleStore?.ResetAllChronicles();
            MemoryStore.ResetAllMemory(_database.Personalities);
            SectionNumber = 0;
            DiplomacyService?.ResetForNewSection();
            SeasonDirector?.InitializeOriginSeason(1, emitEvent: true);
            DropService.PityTracker.RestoreState(_database.Economy.BaseLegendaryPercent, 0);
            BuildAgents();

            if (ChatManager.HasInstance)
            {
                ChatManager.Instance.PostSystemMessage("Ký ức được xóa sạch. Vòng 1 bắt đầu lại từ đầu.");
            }

            StartNewSection();
        }

        public SectionProgressSaveData BuildProgressSnapshot()
        {
            return _persistence.BuildProgressSnapshot(this, GetCurrentPhaseRemainingSeconds());
        }

        public bool TryResumeFromSnapshot()
        {
            if (!_persistence.TryLoadAndApplySnapshot(this, out SectionProgressSaveData snap))
            {
                return false;
            }

            switch (snap.CurrentPhase)
            {
                case GamePhaseType.HeroSelection:
                    _phase1.SetResumeState(snap.PhaseRemainingSeconds);
                    TransitionToPhase(GamePhaseType.HeroSelection);
                    break;
                case GamePhaseType.EquipAndTrade:
                    _phase2.SetResumeState(snap.PhaseRemainingSeconds);
                    TransitionToPhase(GamePhaseType.EquipAndTrade);
                    break;
                case GamePhaseType.SectionEnd:
                    _phase4.SetResumeState(snap.PhaseRemainingSeconds);
                    TransitionToPhase(GamePhaseType.SectionEnd);
                    break;
                default:
                    IntentScheduler?.MarkRestoredIntentsAlreadyAnnounced(this);
                    TransitionToPhase(GamePhaseType.Combat);
                    break;
            }

            return true;
        }

        internal void ApplyRestoredCounters(int sectionNumber, int roundNumber, int lastSectionWinnerAiId)
        {
            SectionNumber = sectionNumber;
            RoundNumber = roundNumber;
            LastSectionWinnerAiId = lastSectionWinnerAiId;
        }

        private float GetCurrentPhaseRemainingSeconds() => CurrentPhase switch
        {
            GamePhaseType.HeroSelection => _phase1 != null ? _phase1.RemainingSeconds : 0f,
            GamePhaseType.EquipAndTrade => _phase2 != null ? _phase2.RemainingSeconds : 0f,
            GamePhaseType.SectionEnd => _phase4 != null ? _phase4.RemainingSeconds : 0f,
            _ => _database != null ? _database.Rules.Phase3TurnTimeout : 40f
        };

        public void SetSimulationSpeed(float multiplier)
        {
            SimulationSpeed = Mathf.Clamp(multiplier, 0.5f, 10f);
        }

        public void SkipCurrentPhase()
        {
            if (_fsm.CurrentState is ISkippablePhaseState skippable)
            {
                skippable.ForceComplete();
            }
        }

        public void StartNewSection()
        {
            SectionNumber++;
            RoundNumber = 1;
            LastSectionWinnerAiId = -1;
            DiplomacyService?.ResetForNewSection();
            MemoryStore.SoftRelaxTrustForNewSection();
            MemoryStore.LastSectionNumber = SectionNumber;
            MemoryStore.Save();

            var roundEvt = SeasonDirector?.RollRoundEventForNewSection();
            if (roundEvt != null && ChatManager.HasInstance)
            {
                ChatManager.Instance.PostSystemMessage($"Sự kiện Vòng: {roundEvt.DisplayName} — {roundEvt.Description}");
            }

            int startCoin = _database.Economy.StartingCoinPerSection;
            for (int i = 0; i < _agents.Count; i++)
            {
                _agents[i].Hero.ResetForNewSection(startCoin);
                _agents[i].DraftedClass = HeroClassType.None;
                _agents[i].IsPhase2Ready = false;
                _agents[i].StayedSilentAboutGoodLoot = false;
                _agents[i].ClearIntentForNewRound();
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = _agents[i].AiId });
            }

            EventBus.Instance.Publish(new SectionChangedEvent { SectionNumber = SectionNumber });
            EventBus.Instance.Publish(new RoundChangedEvent { SectionNumber = SectionNumber, RoundNumber = RoundNumber });

            if (ChatManager.HasInstance)
            {
                ChatManager.Instance.PostSystemMessage($"Vòng {SectionNumber} mở sảnh.");
            }

            TransitionToPhase(GamePhaseType.HeroSelection);
        }

        public void BeginNextRound()
        {
            RoundNumber++;
            AssignUnfilledClassesForRound2Plus();
            EventBus.Instance.Publish(new RoundChangedEvent { SectionNumber = SectionNumber, RoundNumber = RoundNumber });
            TransitionToPhase(GamePhaseType.EquipAndTrade);
        }

        public void EnterSectionEnd(int winnerAiId)
        {
            LastSectionWinnerAiId = winnerAiId;
            TransitionToPhase(GamePhaseType.SectionEnd);
        }

        public void TransitionToPhase(GamePhaseType next)
        {
            GamePhaseType prev = CurrentPhase;
            CurrentPhase = next;

            IState nextState = next switch
            {
                GamePhaseType.HeroSelection => _phase1,
                GamePhaseType.EquipAndTrade => _phase2,
                GamePhaseType.Combat => _phase3,
                GamePhaseType.SectionEnd => _phase4,
                _ => _phase1
            };

            float duration = next switch
            {
                GamePhaseType.HeroSelection => _database.Rules.Phase1DraftDuration,
                GamePhaseType.EquipAndTrade => _database.Rules.Phase2EquipTradeDuration,
                GamePhaseType.Combat => _database.Rules.Phase3TurnTimeout,
                GamePhaseType.SectionEnd => _database.Rules.Phase4SectionEndDuration,
                _ => 60f
            };

            string label = next switch
            {
                GamePhaseType.HeroSelection => "Chọn Tướng",
                GamePhaseType.EquipAndTrade => $"Chợ & Đồ · Hiệp {RoundNumber}",
                GamePhaseType.Combat => $"Giao Chiến · Hiệp {RoundNumber}",
                GamePhaseType.SectionEnd => "Tổng Kết",
                _ => ""
            };

            EventBus.Instance.Publish(new PhaseChangedEvent
            {
                PreviousPhase = prev,
                CurrentPhase = next,
                DurationSeconds = duration,
                PhaseLabel = label
            });

            _fsm.ChangeState(nextState);
            SaveAllProgressNow();
        }

        public AIAgent GetAgent(int aiId)
        {
            for (int i = 0; i < _agents.Count; i++)
            {
                if (_agents[i].AiId == aiId) return _agents[i];
            }
            return null;
        }

        public void AssignClassToAgent(AIAgent agent, HeroClassType classType)
        {
            HeroClassConfig cfg = _database.GetClassConfig(classType);
            if (cfg != null)
            {
                HeroFactory.ConfigureHeroClass(agent.Hero, cfg);
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = agent.AiId });
            }
        }

        /// <summary>
        /// Ensures AIs eliminated from Round 1 due to class conflicts receive remaining open class slots from Round 2 onward.
        /// </summary>
        public void AssignUnfilledClassesForRound2Plus()
        {
            int n = _agents.Count;
            var currentClasses = new HeroClassType[n];
            var eliminatedFlags = new bool[n];
            bool anyNeedsSlot = false;

            for (int i = 0; i < n; i++)
            {
                currentClasses[i] = _agents[i].Hero.ClassType;
                eliminatedFlags[i] = _agents[i].Hero.IsEliminatedThisRound || currentClasses[i] == HeroClassType.None;
                if (eliminatedFlags[i]) anyNeedsSlot = true;
            }

            if (!anyNeedsSlot) return;

            HeroClassType[] assigned = DraftConflictResolver.AssignRound2OpenSlots(currentClasses, eliminatedFlags);
            for (int i = 0; i < n; i++)
            {
                if (!eliminatedFlags[i]) continue;
                AIAgent a = _agents[i];
                a.Hero.IsEliminatedThisRound = false;
                a.DraftedClass = assigned[i];
                AssignClassToAgent(a, assigned[i]);

                if (ChatManager.HasInstance)
                {
                    ChatManager.Instance.PostSystemMessage($"{a.DisplayName} bước vào Hiệp {RoundNumber} trong vai {GetClassNameVi(assigned[i])}.");
                }
            }
        }

        public static string GetClassNameVi(HeroClassType t) => t switch
        {
            HeroClassType.Warrior => "Chiến Binh",
            HeroClassType.Mage => "Pháp Sư",
            HeroClassType.Archer => "Xạ Thủ",
            HeroClassType.Paladin => "Hiệp Sĩ",
            _ => "Chưa Chọn"
        };

        public static string GetRarityNameVi(ItemRarity r) => r switch
        {
            ItemRarity.Common => "Thường",
            ItemRarity.Rare => "Hiếm",
            ItemRarity.Epic => "Sử Thi",
            ItemRarity.Legendary => "Huyền Thoại",
            _ => "Thường"
        };

        private void SubscribeControllerEvents()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<DialogueBackendChangedEvent>(OnDialogueBackendChanged);
            bus.Unsubscribe<DiplomacyPactChangedEvent>(OnDiplomacyPactChanged);
            bus.Unsubscribe<DiplomacyBetrayalEvent>(OnDiplomacyBetrayal);
            bus.Unsubscribe<WantedStatusChangedEvent>(OnWantedStatusChanged);

            bus.Subscribe<DialogueBackendChangedEvent>(OnDialogueBackendChanged);
            bus.Subscribe<DiplomacyPactChangedEvent>(OnDiplomacyPactChanged);
            bus.Subscribe<DiplomacyBetrayalEvent>(OnDiplomacyBetrayal);
            bus.Subscribe<WantedStatusChangedEvent>(OnWantedStatusChanged);
        }

        private void OnDialogueBackendChanged(DialogueBackendChangedEvent e)
        {
            IntentScheduler?.OnAiBackendHotSwapped(this);
        }

        private void OnDiplomacyPactChanged(DiplomacyPactChangedEvent e)
        {
            string pactVi = e.Type == PactType.Alliance ? "Liên minh" : "Đình chiến";
            if (e.Status == PactStatus.Active)
            {
                string msg = $"{e.NameA} và {e.NameB} đã ký kết {pactVi}!";
                if (ChatManager.HasInstance) ChatManager.Instance.PostSystemMessage(msg);
                ChronicleStore?.Append(new ChronicleRecord
                {
                    Section = SectionNumber, Round = RoundNumber, AiId = e.AiA, TargetAiId = e.AiB,
                    SenderName = e.NameA, TargetName = e.NameB, Kind = ChronicleEntryKind.Event,
                    Subject = "DiplomacyPact", EmotionalWeight = 0.35f, Text = msg
                });
            }
            else if (e.Status == PactStatus.ExpiredHonored)
            {
                string msg = $"{pactVi} giữa {e.NameA} và {e.NameB} kết thúc trọn vẹn (+Tin cậy).";
                if (ChatManager.HasInstance) ChatManager.Instance.PostSystemMessage(msg);
            }
        }

        private void OnDiplomacyBetrayal(DiplomacyBetrayalEvent e)
        {
            SeasonDirector?.RecordSectionStatsForTitles(betrayerId: e.BetrayerAiId);
            string pactVi = e.BrokenPactType == PactType.Alliance ? "Liên minh" : "Đình chiến";
            string msg = $"Phản Bội! {e.BetrayerName} đã đâm sau lưng {e.VictimName}, phá vỡ {pactVi}!";
            if (ChatManager.HasInstance) ChatManager.Instance.PostSystemMessage(msg);
            ChronicleStore?.Append(new ChronicleRecord
            {
                Section = SectionNumber, Round = RoundNumber, AiId = e.BetrayerAiId, TargetAiId = e.VictimAiId,
                SenderName = e.BetrayerName, TargetName = e.VictimName, Kind = ChronicleEntryKind.Event,
                Subject = "DiplomacyBetrayal", EmotionalWeight = -0.95f, Text = msg
            });
        }

        private void OnWantedStatusChanged(WantedStatusChangedEvent e)
        {
            if (e.IsWanted)
            {
                string msg = $"{e.DisplayName} bị gắn lệnh TRUY NÃ ({e.RemainingRounds} hiệp · thưởng +{e.BountyCoin}C cho kẻ kết liễu).";
                if (ChatManager.HasInstance) ChatManager.Instance.PostSystemMessage(msg);
            }
            else if (e.ClaimedByAiId >= 0 && e.BountyCoin > 0)
            {
                string msg = $"{e.ClaimedByName} hạ gục kẻ TRUY NÃ {e.DisplayName}, lĩnh thưởng +{e.BountyCoin}C!";
                if (ChatManager.HasInstance) ChatManager.Instance.PostSystemMessage(msg);
                ChronicleStore?.Append(new ChronicleRecord
                {
                    Section = SectionNumber, Round = RoundNumber, AiId = e.ClaimedByAiId, TargetAiId = e.AiId,
                    SenderName = e.ClaimedByName, TargetName = e.DisplayName, Kind = ChronicleEntryKind.Event,
                    Subject = "WantedClaimed", EmotionalWeight = 0.5f, Text = msg
                });
            }
        }

        private void OnCommentaryEmitted(string line, HighlightEvent hl)
        {
            if (ChatManager.HasInstance && !string.IsNullOrWhiteSpace(line))
            {
                string cName = _database?.HighlightConfig != null ? _database.HighlightConfig.CommentatorName : "Bình Luận Viên";
                Color cCol = _database?.HighlightConfig != null ? _database.HighlightConfig.CommentatorColor : new Color(0.98f, 0.84f, 0.36f);
                ChatManager.Instance.PostCommentaryMessage(cName, line, cCol);
            }
        }

        private void PostOpponentInsightThought(int observerAiId, string thoughtText)
        {
            if (string.IsNullOrWhiteSpace(thoughtText)) return;
            var observer = GetAgent(observerAiId);
            if (observer == null) return;
            observer.Memory.RecordThought(thoughtText);
            if (ChatManager.HasInstance)
            {
                ChatManager.Instance.PostInnerThoughtDirect(observerAiId, observer.DisplayName, observer.Personality.ThemeColor, thoughtText);
            }
        }

        protected override void OnDestroy()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<DialogueBackendChangedEvent>(OnDialogueBackendChanged);
            bus.Unsubscribe<DiplomacyPactChangedEvent>(OnDiplomacyPactChanged);
            bus.Unsubscribe<DiplomacyBetrayalEvent>(OnDiplomacyBetrayal);
            bus.Unsubscribe<WantedStatusChangedEvent>(OnWantedStatusChanged);
            OpponentModelService?.Dispose();
            AIInspectorView.OpponentModelSectionProvider = null;
            if (CommentaryService != null) CommentaryService.OnCommentaryEmitted -= OnCommentaryEmitted;
            CommentaryService?.Dispose();
            DramaService?.Dispose();
            AIInspectorView.RivalrySectionProvider = null;
            AIInspectorView.SeasonBadgesProvider = null;
            IntentScheduler?.Dispose();
            ChronicleStore?.Flush();
            _tacticalEvaluator?.Dispose();
            base.OnDestroy();
        }
    }

    public interface ISkippablePhaseState : IState
    {
        void ForceComplete();
    }
}
