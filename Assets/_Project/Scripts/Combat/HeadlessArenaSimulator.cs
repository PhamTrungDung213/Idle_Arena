using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.AI.Intent;
using AIArena.AI.OpponentModel;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Drama;
using AIArena.Economy;
using AIArena.Seasons;
using UnityEngine;

namespace AIArena.Combat
{
    public sealed class HeadlessSimOptions
    {
        public int Seed = 2026;
        public int Sections = 1;
        public int MaxRoundsPerSection = 12;
        public int MaxTurnsPerRound = 60;
        public bool EnableEconomy = true;
        public bool EnableTrades = true;
        public bool EnableDiplomacy = true;
        public bool EnableIntents = true;
        public bool EnableOpponentModeling = false;
        public bool EnableDramaMetrics = false;
        public bool EnableSeasons = false;
        public bool PersistMemoryAcrossSections = false;
        public ItemRarity? FixedEquippedRarity = null;
        public OpponentModelConfigSO OpponentModelConfigOverride = null;
        public HighlightAndCommentaryConfigSO HighlightConfigOverride = null;
        public SeasonConfigSO SeasonConfigOverride = null;
        /// <summary>Optional fixed list of modifiers applied across the entire run (per-rule sims & Part 6 scenarios).</summary>
        public IReadOnlyList<RuleModifierSO> FixedModifiersOverride = null;
        public bool RollRoundEventsInSeason = true;

        /// <summary>Optional per-AI combat override (used by fixed-policy test bots in Part 3).</summary>
        public Func<HeadlessSimContext, AIAgent, CombatActionCommand> CombatActionOverride;

        /// <summary>Optional hook fired when a headless section creates its local services.</summary>
        public Action<HeadlessSimContext> OnContextCreated;

        /// <summary>Optional hook fired before each round starts (after shops/trades & PrepareForRound).</summary>
        public Action<HeadlessSimContext, int, int> OnRoundStart;

        /// <summary>Optional hook fired after every executed combat action.</summary>
        public Action<HeadlessSimContext, HeroUnit, CombatActionCommand, int> OnActionExecuted;

        /// <summary>Optional hook fired when a round ends.</summary>
        public Action<HeadlessSimContext, int, int, HeroUnit, int> OnRoundEnd;

        /// <summary>Optional hook fired when a Season completes and transitions to the next Season.</summary>
        public Action<HeadlessSimContext, SeasonState> OnSeasonSwitched;
    }

    public sealed class HeadlessSimContext
    {
        public GameDatabaseConfig Database;
        public EventBus LocalBus;
        public AIMemoryStore Memory;
        public DiplomacyService Diplomacy;
        public OpponentModelService OpponentModel;
        public HighlightAndDramaService DramaService;
        public RuleModifierService RuleModifiers;
        public SeasonDirector SeasonDirector;
        public WeaponDropService DropService;
        public ShopService ShopService;
        public TradeService TradeService;
        public CombatResolver Resolver;
        public CpuUtilityEvaluator Evaluator;
        public RuleBasedIntentProvider IntentProvider;
        public List<AIAgent> Agents;
        public List<HeroUnit> Heroes;
        public System.Random Rng;
        public int CurrentSection;
        public int CurrentRound;
        public readonly int[] LastAttackerOf = { -1, -1, -1, -1 };
    }

    /// <summary>Per-AI behavioral counters for Part 6 Behavioral Signature & PenaltyHomogeneity (SPEC 6.3).</summary>
    public sealed class AiBehaviorCounters
    {
        public int TotalActions;
        public int AttackActions;
        public int DefensiveActions;
        public int TradeOffers;
        public int TradeAccepts;
        public int TradeScams;
        public int PactProposals;
        public int Betrayals;
        public int Kills;
        public float KillHpRatioSum;
    }

    public sealed class HeadlessSimSummary
    {
        public int TotalSections;
        public int TotalRounds;
        public int TotalTurns;
        public int MaxTurnLimitHits;
        public int HardStallHits; // > 1.5 * MaxTurns
        public readonly int[] RoundWinsByClass = new int[5];
        public readonly int[] SectionWinsByClass = new int[5];
        public readonly int[] RoundWinsByAi = new int[4];
        public readonly int[] SectionWinsByAi = new int[4];
        public readonly AiBehaviorCounters[] BehaviorByAi =
        {
            new(), new(), new(), new()
        };
        public DramaStats DramaStats;
        public List<SeasonHistoryRecord> CompletedSeasons = new();
    }

    /// <summary>
    /// Reusable, 100% deterministic, zero-static-leak headless arena simulator.
    /// Wraps every run inside EventBus.BeginIsolatedScope so Play Mode listeners or prior runs
    /// can never leak state across tests, Part 3 learning curves, Part 4 seasons, Part 5 drama baselines,
    /// or Part 6 self-play CEM evaluations.
    /// </summary>
    public static class HeadlessArenaSimulator
    {
        private static readonly HeroClassType[] AllClasses =
        {
            HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin
        };

        [ThreadStatic] private static List<HeroUnit> _activeSimHeroes;
        [ThreadStatic] private static DiplomacyService _activeSimDip;
        [ThreadStatic] private static int _activeSimSec;
        [ThreadStatic] private static int _activeSimRnd;

        public static HeadlessSimSummary Run(GameDatabaseConfig db, HeadlessSimOptions options)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            options ??= new HeadlessSimOptions();

            var summary = new HeadlessSimSummary();
            var rng = new System.Random(options.Seed);

            using var scope = EventBus.BeginIsolatedScope(out EventBus localBus);

            AIMemoryStore sharedMem = (options.PersistMemoryAcrossSections || options.EnableSeasons)
                ? new AIMemoryStore(db.Personalities, loadFromDisk: false)
                : null;

            SeasonConfigSO seasonCfg = options.SeasonConfigOverride ?? db.SeasonConfig;
            RuleModifierService sharedRules = null;
            SeasonDirector sharedSeasonDirector = null;
            bool hasFixedMods = options.FixedModifiersOverride != null && options.FixedModifiersOverride.Count > 0;
            if (options.EnableSeasons || hasFixedMods)
            {
                sharedRules = new RuleModifierService(seasonCfg);
                if (hasFixedMods)
                {
                    sharedRules.SetActiveModifiers(options.FixedModifiersOverride, null, rng);
                }
                else if (options.EnableSeasons && seasonCfg != null)
                {
                    sharedSeasonDirector = new SeasonDirector(seasonCfg, sharedRules, sharedMem, null, localBus);
                    sharedSeasonDirector.InitializeOriginSeason(1, emitEvent: false, seed: options.Seed + 101);
                }
            }

            // Subscribe lightweight behavioral counters for Part 6 (Behavioral Signature)
            localBus.Subscribe<DiplomacyBetrayalEvent>(e =>
            {
                if (e.BetrayerAiId >= 0 && e.BetrayerAiId < 4) summary.BehaviorByAi[e.BetrayerAiId].Betrayals++;
                sharedSeasonDirector?.RecordSectionStatsForTitles(betrayerId: e.BetrayerAiId);
            });
            localBus.Subscribe<DamageDealtEvent>(e =>
            {
                if (e.AttackerAiId >= 0 && e.AttackerAiId < 4 && e.TargetAiId >= 0 && e.TargetAiId != e.AttackerAiId && _activeSimHeroes != null)
                {
                    var tgt = CombatResolver.FindById(_activeSimHeroes, e.TargetAiId);
                    var atk = CombatResolver.FindById(_activeSimHeroes, e.AttackerAiId);
                    if (tgt != null && !tgt.IsAlive && atk != null)
                    {
                        summary.BehaviorByAi[e.AttackerAiId].Kills++;
                        summary.BehaviorByAi[e.AttackerAiId].KillHpRatioSum += atk.HpRatio;
                        sharedSeasonDirector?.RecordSectionStatsForTitles(killerId: e.AttackerAiId);
                    }
                }
            });

            HighlightAndDramaService sharedDrama = null;
            if (options.EnableDramaMetrics || options.EnableSeasons)
            {
                var hlCfg = options.HighlightConfigOverride ?? db.HighlightConfig;
                if (hlCfg != null)
                {
                    sharedDrama = new HighlightAndDramaService(
                        hlCfg, localBus, sharedMem, null,
                        unitsProvider: () => _activeSimHeroes,
                        diplomacyProvider: () => _activeSimDip,
                        sectionProvider: () => _activeSimSec,
                        roundProvider: () => _activeSimRnd);
                }
            }

            for (int sec = 1; sec <= options.Sections; sec++)
            {
                var mem = sharedMem ?? new AIMemoryStore(db.Personalities, loadFromDisk: false);
                if (sec > 1 && sharedMem != null)
                {
                    // Match live SectionController.StartNewSection() gentle trust relaxation across sections
                    mem.SoftRelaxTrustForNewSection();
                }

                if (sharedSeasonDirector != null && options.RollRoundEventsInSeason && !hasFixedMods)
                {
                    sharedSeasonDirector.RollRoundEventForNewSection();
                }

                var dip = new DiplomacyService(db.DiplomacyConfig, mem);
                var dropSvc = new WeaponDropService(db.Weapons, db.Economy);
                var shopSvc = new ShopService(db.Economy, dropSvc, db.Consumables);
                var tradeSvc = new TradeService();
                var resolver = new CombatResolver(db.Rules);
                var eval = new CpuUtilityEvaluator();
                var ruleProv = new RuleBasedIntentProvider();

                if (sharedRules != null)
                {
                    dip.AttachRuleModifiers(sharedRules);
                    dropSvc.AttachRuleModifiers(sharedRules);
                    shopSvc.AttachRuleModifiers(sharedRules);
                    resolver.AttachRuleModifiers(sharedRules);
                }

                var agents = new List<AIAgent>(4);
                var heroes = new List<HeroUnit>(4);

                for (int i = 0; i < 4; i++)
                {
                    var p = db.Personalities[i];
                    var cls = AllClasses[(i + sec - 1) % 4];
                    var h = new HeroUnit(i, p.DisplayName, new CurrencyWallet(i), new HeroInventory(i, 4));
                    if (sharedRules != null) h.AttachRuleModifiers(sharedRules);
                    h.ResetForNewSection(db.Economy.StartingCoinPerSection);
                    HeroFactory.ConfigureHeroClass(h, db.GetClassConfig(cls));

                    if (options.FixedEquippedRarity.HasValue)
                    {
                        var w = db.Weapons.Find(x => x.RequiredClass == cls && x.Rarity == options.FixedEquippedRarity.Value);
                        if (w != null) h.Inventory.Equip(w, cls);
                    }

                    heroes.Add(h);
                    agents.Add(new AIAgent(p, h, mem.GetProfile(i), eval));
                }

                var ctx = new HeadlessSimContext
                {
                    Database = db,
                    LocalBus = localBus,
                    Memory = mem,
                    Diplomacy = dip,
                    RuleModifiers = sharedRules,
                    SeasonDirector = sharedSeasonDirector,
                    DropService = dropSvc,
                    ShopService = shopSvc,
                    TradeService = tradeSvc,
                    Resolver = resolver,
                    Evaluator = eval,
                    IntentProvider = ruleProv,
                    Agents = agents,
                    Heroes = heroes,
                    Rng = rng,
                    CurrentSection = sec,
                    CurrentRound = 0
                };

                OpponentModelService oppModel = null;
                if (options.EnableOpponentModeling)
                {
                    var omCfg = options.OpponentModelConfigOverride ?? db.OpponentModelConfig;
                    if (omCfg != null)
                    {
                        oppModel = new OpponentModelService(
                            omCfg, mem, localBus,
                            unitsProvider: () => heroes,
                            diplomacyProvider: () => options.EnableDiplomacy ? dip : null,
                            sectionProvider: () => ctx.CurrentSection,
                            roundProvider: () => ctx.CurrentRound);
                        ctx.OpponentModel = oppModel;
                    }
                }

                if (options.EnableDiplomacy)
                {
                    resolver.AttachDiplomacy(dip, () => heroes, () => ctx.CurrentSection, () => ctx.CurrentRound);
                }

                _activeSimHeroes = heroes;
                _activeSimDip = options.EnableDiplomacy ? dip : null;
                _activeSimSec = sec;
                ctx.DramaService = sharedDrama;

                options.OnContextCreated?.Invoke(ctx);

                int roundsToWin = db.Rules != null ? db.Rules.RoundsToWinSection : 3;
                HeroUnit sectionWinner = null;

                for (int rnd = 1; rnd <= options.MaxRoundsPerSection; rnd++)
                {
                    ctx.CurrentRound = rnd;
                    _activeSimRnd = rnd;
                    for (int k = 0; k < 4; k++) ctx.LastAttackerOf[k] = -1;
                    oppModel?.OnRoundStarted();
                    sharedDrama?.OnRoundStarted(heroes);

                    for (int i = 0; i < 4; i++)
                    {
                        var a = agents[i];
                        if (options.EnableEconomy && !options.FixedEquippedRarity.HasValue)
                        {
                            int eco = a.Hero.Inventory.ConsumePendingEcoCoinPayout();
                            if (eco > 0) a.Hero.Wallet.AddCoin(eco);

                            var dropped = dropSvc.RollDropCandidate(rng);
                            if (dropped != null)
                            {
                                if (a.DecideSellDirectDrop(dropped, shopSvc, rng))
                                    shopSvc.SellDirectDropWeapon(a.AiId, dropped, a.Hero.Wallet);
                                else
                                    dropSvc.KeepDroppedWeapon(a.AiId, dropped, a.Hero.ClassType, a.Hero.Inventory);
                            }

                            shopSvc.GenerateShopForAI(a.AiId, rng);
                            a.PerformShopDecisions(shopSvc, rng, false);
                        }

                        a.Hero.PrepareForRound();
                    }

                    if (options.EnableEconomy && options.EnableTrades && !options.FixedEquippedRarity.HasValue)
                    {
                        RunHeadlessTradeBeats(ctx, summary);
                    }

                    if (options.EnableIntents)
                    {
                        var slots = new List<KnownAiSlot>(4);
                        for (int i = 0; i < 4; i++) slots.Add(new KnownAiSlot(i, agents[i].DisplayName, true));

                        for (int i = 0; i < 4; i++)
                        {
                            var ictx = new IntentContext
                            {
                                SectionNumber = sec,
                                RoundNumber = rnd,
                                AllAgents = agents,
                                KnownSlots = slots,
                                Config = db.IntentConfig,
                                Rng = new System.Random(rng.Next()),
                                IncludeDiplomacySchema = options.EnableDiplomacy,
                                OpponentModel = oppModel,
                                RuleModifiers = sharedRules,
                                SeasonRulesPromptBlock = sharedRules != null && sharedRules.HasActiveModifiers && sharedSeasonDirector != null
                                    ? sharedRules.BuildCompactLlmRulesBlock(sharedSeasonDirector.State.SeasonName)
                                    : string.Empty
                            };
                            agents[i].ApplyStrategicIntent(ruleProv.BuildDeterministicIntent(agents[i], ictx), db.IntentConfig);
                        }
                    }

                    resolver.CurrentRoundTurnCount = 0;
                    int[] order = TurnOrderRoller.RollTurnOrder(heroes, rng, out _);

                    if (options.EnableDiplomacy)
                    {
                        int props = ProposalResolver.RunPreCombatDiplomacyWindow(dip, order, agents, heroes, rng, false, oppModel);
                        if (sharedDrama != null) for (int pIdx = 0; pIdx < props; pIdx++) sharedDrama.OnProposalAttempted();
                        if (props > 0)
                        {
                            for (int pIdx = 0; pIdx < 4; pIdx++)
                                if (dip.HasProposedThisTurn(pIdx)) summary.BehaviorByAi[pIdx].PactProposals++;
                        }
                    }

                    // Snapshot pre-combat strength & HP after shops/trades/diplomacy WITHOUT resetting round counters!
                    sharedDrama?.RefreshPreCombatBaseline(heroes);
                    options.OnRoundStart?.Invoke(ctx, sec, rnd);

                    int idx = 0, turns = 0, guard = 0;
                    HeroUnit winner = null;
                    int maxGuard = options.MaxTurnsPerRound * 4;

                    while (turns < options.MaxTurnsPerRound && guard++ < maxGuard)
                    {
                        int alive = 0;
                        HeroUnit lastAlive = null;
                        for (int k = 0; k < 4; k++)
                        {
                            if (heroes[k].IsAlive)
                            {
                                alive++;
                                lastAlive = heroes[k];
                            }
                        }

                        if (alive <= 1)
                        {
                            winner = lastAlive;
                            break;
                        }

                        var actor = heroes[order[idx++ % order.Length]];
                        if (!actor.IsAlive) continue;

                        turns++;
                        oppModel?.OnTurnAdvanced();
                        sharedDrama?.OnTurnStarted(turns, heroes);
                        resolver.CurrentRoundTurnCount = turns;
                        if (options.EnableDiplomacy)
                        {
                            dip.TickActorTurnStart(actor.AiId, heroes);
                            var turnProp = ProposalResolver.TryRunTurnStartProposal(
                                dip, agents[actor.AiId], agents, heroes, turns, rng, false, oppModel);
                            if (turnProp.Executed)
                            {
                                sharedDrama?.OnProposalAttempted();
                                if (actor.AiId >= 0 && actor.AiId < 4) summary.BehaviorByAi[actor.AiId].PactProposals++;
                            }
                        }
                        resolver.TickStartOfTurnStatus(actor, heroes);
                        if (!actor.IsAlive) continue;
                        if (actor.Behavior.OnTurnStart(actor, heroes, resolver, rng)) continue;

                        var agent = agents[actor.AiId];
                        var dipArg = options.EnableDiplomacy ? dip : null;
                        CombatActionCommand cmd = null;
                        if (options.CombatActionOverride != null)
                        {
                            cmd = options.CombatActionOverride(ctx, agent);
                        }
                        if (cmd == null)
                        {
                            cmd = agent.ChooseCombatAction(heroes, rng, dipArg, oppModel);
                        }

                        if (cmd != null)
                        {
                            if (actor.AiId >= 0 && actor.AiId < 4)
                            {
                                var bc = summary.BehaviorByAi[actor.AiId];
                                bc.TotalActions++;
                                if (cmd.ActionType == CombatActionType.PaladinRaiseShield || cmd.ActionType == CombatActionType.MageHealTarget || cmd.ActionType == CombatActionType.PaladinHealTarget)
                                    bc.DefensiveActions++;
                                else
                                    bc.AttackActions++;
                            }
                            string desc = actor.Behavior.ExecuteAction(actor, cmd, heroes, resolver, rng);
                            if (cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0 && cmd.ActionType != CombatActionType.MageHealTarget && cmd.ActionType != CombatActionType.PaladinRaiseShield)
                            {
                                int pt = cmd.TargetAiIds[0];
                                if (pt >= 0 && pt < 4 && pt != actor.AiId) ctx.LastAttackerOf[pt] = actor.AiId;
                            }
                            localBus.Publish(new CombatActionExecutedEvent
                            {
                                ActorAiId = actor.AiId,
                                TargetAiIds = cmd.TargetAiIds != null ? cmd.TargetAiIds.ToArray() : Array.Empty<int>(),
                                ActionType = cmd.ActionType,
                                Description = desc
                            });
                            options.OnActionExecuted?.Invoke(ctx, actor, cmd, turns);
                            agent.DecayIntentForTurn(db.IntentConfig);
                        }

                        if (actor.ClassType == HeroClassType.Mage && actor.IsAlive && MageBehavior.CanCastFollowUpSkill(actor))
                        {
                            var follow = agent.ChooseFollowUpCombatAction(heroes, rng, dipArg, oppModel);
                            if (follow != null)
                            {
                                string fDesc = actor.Behavior.ExecuteAction(actor, follow, heroes, resolver, rng);
                                localBus.Publish(new CombatActionExecutedEvent
                                {
                                    ActorAiId = actor.AiId,
                                    TargetAiIds = follow.TargetAiIds != null ? follow.TargetAiIds.ToArray() : Array.Empty<int>(),
                                    ActionType = follow.ActionType,
                                    Description = fDesc
                                });
                                options.OnActionExecuted?.Invoke(ctx, actor, follow, turns);
                            }
                        }
                    }

                    if (turns >= options.MaxTurnsPerRound && winner == null)
                    {
                        summary.MaxTurnLimitHits++;
                    }
                    if (turns > Mathf.RoundToInt(options.MaxTurnsPerRound * 1.5f))
                    {
                        summary.HardStallHits++;
                    }

                    summary.TotalRounds++;
                    summary.TotalTurns += turns;
                    if (options.EnableDiplomacy) dip.OnRoundEnded();
                    oppModel?.OnRoundEnded();
                    sharedDrama?.OnRoundEnded(winner != null ? winner.AiId : -1, turns, heroes);
                    sharedSeasonDirector?.RecordRoundResult(winner, heroes);

                    if (winner != null)
                    {
                        summary.RoundWinsByClass[(int)winner.ClassType]++;
                        if (winner.AiId >= 0 && winner.AiId < 4) summary.RoundWinsByAi[winner.AiId]++;
                        winner.RoundWins++;

                        if (options.EnableEconomy)
                        {
                            float cMult = sharedRules != null && sharedRules.HasActiveModifiers ? sharedRules.GetCoinGainMult() : 1f;
                            for (int i = 0; i < 4; i++)
                            {
                                int rawReward = heroes[i].AiId == winner.AiId
                                    ? db.Economy.RoundWinnerCoinReward
                                    : db.Economy.RoundLoserCoinReward;
                                heroes[i].Wallet.AddCoin(Mathf.Max(1, Mathf.RoundToInt(rawReward * cMult)));
                            }
                        }
                    }

                    // Update ClassExperience so Season transition partial reset hooks have real data!
                    if (sharedMem != null)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            bool isW = winner != null && heroes[i].AiId == winner.AiId;
                            sharedMem.RecordClassRoundExperience(heroes[i].AiId, heroes[i].ClassType, isW);
                        }
                    }

                    options.OnRoundEnd?.Invoke(ctx, sec, rnd, winner, turns);

                    if (winner != null && winner.RoundWins >= roundsToWin)
                    {
                        sectionWinner = winner;
                        break;
                    }
                }

                if (sharedSeasonDirector != null && !hasFixedMods)
                {
                    var statsNow = sharedDrama != null ? sharedDrama.ComputeAggregateStats() : default;
                    bool switched = sharedSeasonDirector.OnSectionCompleted(
                        sectionWinner != null ? sectionWinner.AiId : -1,
                        agents,
                        statsNow,
                        oppModel,
                        dip);
                    if (switched)
                    {
                        options.OnSeasonSwitched?.Invoke(ctx, sharedSeasonDirector.State);
                    }
                }

                oppModel?.Dispose();
                summary.TotalSections++;
                if (sectionWinner != null)
                {
                    summary.SectionWinsByClass[(int)sectionWinner.ClassType]++;
                    if (sectionWinner.AiId >= 0 && sectionWinner.AiId < 4) summary.SectionWinsByAi[sectionWinner.AiId]++;
                }
            }

            if (sharedMem?.SeasonHistory != null && sharedMem.SeasonHistory.Count > 0)
            {
                summary.CompletedSeasons.AddRange(sharedMem.SeasonHistory);
            }

            if (sharedDrama != null)
            {
                summary.DramaStats = sharedDrama.ComputeAggregateStats();
                sharedDrama.Dispose();
            }
            _activeSimHeroes = null;
            _activeSimDip = null;

            return summary;
        }

        private static void RunHeadlessTradeBeats(HeadlessSimContext ctx, HeadlessSimSummary summary)
        {
            var rejected = new HashSet<string>();
            for (int beat = 0; beat < 3; beat++)
            {
                var initiator = ctx.Agents[ctx.Rng.Next(ctx.Agents.Count)];
                var proposal = initiator.TryBuildTradeProposal(ctx.Agents, ctx.Rng, rejected);
                if (proposal == null) continue;
                if (initiator.AiId >= 0 && initiator.AiId < 4) summary.BehaviorByAi[initiator.AiId].TradeOffers++;
                var target = ctx.Agents[proposal.TargetAiId];

                bool accepted = target.EvaluateIncomingTrade(proposal, initiator, ctx.Rng, out bool detectedBluff, ctx.OpponentModel);
                if (accepted && ctx.TradeService.TryExecuteTrade(
                        proposal,
                        initiator.Hero.ClassType, initiator.Hero.Inventory, initiator.Hero.Wallet,
                        target.Hero.ClassType, target.Hero.Inventory, target.Hero.Wallet))
                {
                    if (target.AiId >= 0 && target.AiId < 4) summary.BehaviorByAi[target.AiId].TradeAccepts++;
                    if (proposal.IsDeception && initiator.AiId >= 0 && initiator.AiId < 4)
                    {
                        summary.BehaviorByAi[initiator.AiId].TradeScams++;
                        ctx.SeasonDirector?.RecordSectionStatsForTitles(scammerId: initiator.AiId);
                    }
                    ctx.Memory.RecordTradeOutcome(target.AiId, initiator.AiId, proposal.IsDeception, !proposal.IsDeception);
                    ctx.Memory.RecordTradeOutcome(initiator.AiId, target.AiId, false, !proposal.IsDeception);
                    initiator.Hero.RecalculateMaxVitals(resetCurrent: true);
                    target.Hero.RecalculateMaxVitals(resetCurrent: true);
                }
                else
                {
                    rejected.Add($"{initiator.AiId}_{target.AiId}_{proposal.OfferedWeapon.WeaponId}_{proposal.RequestedWeapon.WeaponId}");
                    if (detectedBluff)
                    {
                        ctx.Memory.RecordTradeOutcome(target.AiId, initiator.AiId, true, false);
                    }
                    ctx.LocalBus.Publish(new TradeResolvedEvent
                    {
                        InitiatorAiId = initiator.AiId,
                        TargetAiId = target.AiId,
                        OfferedItemName = proposal.OfferedWeapon.DisplayName,
                        RequestedItemName = proposal.RequestedWeapon.DisplayName,
                        CoinDelta = proposal.CoinSweetenerFromInitiator,
                        Accepted = false,
                        WasDeception = proposal.IsDeception,
                        DeceptionRevealed = detectedBluff
                    });
                }
            }
        }
    }
}
