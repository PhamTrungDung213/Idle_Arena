using System.Collections.Generic;
using AIArena.AI;
using AIArena.Chat;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using UnityEngine;

namespace AIArena.Visuals
{
    /// <summary>
    /// Spawns and manages the 4 standalone class-specific Pixelsmith Hero Prefabs
    /// (Hero_Warrior, Hero_Mage, Hero_Archer, Hero_Paladin) on the 4 symmetric 2.5D isometric
    /// pedestals around the Y-sorted mossy center shrine, drives Pixelsmith combat animations,
    /// renders Under-Foot Skill Telegraph badges with 128x128 icons, and floor-level aim lines.
    /// </summary>
    public sealed class ArenaStageController : MonoBehaviour
    {
        [SerializeField] private HeroVisualController _heroVisualPrefab;
        [SerializeField] private HeroVisualController _warriorPrefab;
        [SerializeField] private HeroVisualController _magePrefab;
        [SerializeField] private HeroVisualController _archerPrefab;
        [SerializeField] private HeroVisualController _paladinPrefab;
        [SerializeField] private Transform[] _spawnPoints = new Transform[4];
        [SerializeField] private SpriteRenderer _centerDiceRenderer;
        [SerializeField] private Sprite[] _diceFaceSprites = new Sprite[6];

        private readonly Dictionary<int, HeroVisualController> _visuals = new();
        private readonly LineRenderer[] _telegraphLines = new LineRenderer[3];
        private Material _telegraphLineMat;
        private Color _telegraphBaseColor = Color.yellow;
        private int _activeTelegraphLineCount;
        private float _diceSpinTimer;
        private int _finalDiceFace = 1;

        public void SetReferences(
            HeroVisualController fallbackPrefab,
            Transform[] spawnPoints,
            SpriteRenderer diceRenderer,
            Sprite[] diceSprites,
            HeroVisualController warriorPrefab = null,
            HeroVisualController magePrefab = null,
            HeroVisualController archerPrefab = null,
            HeroVisualController paladinPrefab = null)
        {
            _heroVisualPrefab = fallbackPrefab;
            _warriorPrefab = warriorPrefab;
            _magePrefab = magePrefab;
            _archerPrefab = archerPrefab;
            _paladinPrefab = paladinPrefab;
            _spawnPoints = spawnPoints;
            _centerDiceRenderer = diceRenderer;
            _diceFaceSprites = diceSprites;
        }

        private void OnEnable()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Subscribe<HeroStatsUpdatedEvent>(OnHeroStatsUpdated);
            bus.Subscribe<HeroDraftUpdatedEvent>(OnHeroDraftUpdated);
            bus.Subscribe<TurnStartedEvent>(OnTurnStarted);
            bus.Subscribe<CombatActionTelegraphEvent>(OnCombatTelegraph);
            bus.Subscribe<CombatActionExecutedEvent>(OnCombatAction);
            bus.Subscribe<DamageDealtEvent>(OnDamageDealt);
            bus.Subscribe<DiceRolledEvent>(OnDiceRolled);
            bus.Subscribe<ChatMessagePostedEvent>(OnChatMessagePosted);
            bus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Subscribe<RoundEndedEvent>(OnRoundEnded);
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Unsubscribe<HeroStatsUpdatedEvent>(OnHeroStatsUpdated);
            bus.Unsubscribe<HeroDraftUpdatedEvent>(OnHeroDraftUpdated);
            bus.Unsubscribe<TurnStartedEvent>(OnTurnStarted);
            bus.Unsubscribe<CombatActionTelegraphEvent>(OnCombatTelegraph);
            bus.Unsubscribe<CombatActionExecutedEvent>(OnCombatAction);
            bus.Unsubscribe<DamageDealtEvent>(OnDamageDealt);
            bus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);
            bus.Unsubscribe<ChatMessagePostedEvent>(OnChatMessagePosted);
            bus.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Unsubscribe<RoundEndedEvent>(OnRoundEnded);
            HideTelegraphLines();
        }

        private void Start()
        {
            if (_centerDiceRenderer != null) _centerDiceRenderer.enabled = false;
            EnsureVisualsSpawned();
        }

        private HeroVisualController ResolvePrefabForAgent(AIAgent agent)
        {
            HeroClassType cls = agent?.Hero?.ClassConfig != null ? agent.Hero.ClassConfig.ClassType : agent != null ? agent.DraftedClass : HeroClassType.Warrior;

            if (agent?.Hero?.ClassConfig?.HeroPrefab != null)
            {
                var fromCfg = agent.Hero.ClassConfig.HeroPrefab.GetComponent<HeroVisualController>();
                if (fromCfg != null) return fromCfg;
            }

            HeroVisualController specific = cls switch
            {
                HeroClassType.Warrior => _warriorPrefab,
                HeroClassType.Mage => _magePrefab,
                HeroClassType.Archer => _archerPrefab,
                HeroClassType.Paladin => _paladinPrefab,
                _ => null
            };
            return specific != null ? specific : _heroVisualPrefab;
        }

        private void EnsureVisualsSpawned()
        {
            if (!SectionController.HasInstance || !SectionController.Instance.IsInitialized) return;
            var agents = SectionController.Instance.Agents;

            for (int i = 0; i < agents.Count && i < _spawnPoints.Length; i++)
            {
                AIAgent agent = agents[i];
                int aiId = agent.AiId;
                HeroClassType desiredClass = agent.Hero.ClassType;
                Vector3 pos = _spawnPoints[i] != null ? _spawnPoints[i].position : GetFallbackIsoPos(i);
                bool flipX = (i == 1 || i == 3); // East-side heroes face West/SW inward toward center shrine!

                if (_visuals.TryGetValue(aiId, out var existing) && existing != null)
                {
                    if (existing.BoundClass == desiredClass)
                    {
                        existing.SyncFromAgent(agent);
                        continue;
                    }
                    // Class switched during Draft or new Section -> cleanly swap to that class's standalone prefab!
                    Destroy(existing.gameObject);
                    _visuals.Remove(aiId);
                }

                HeroVisualController prefab = ResolvePrefabForAgent(agent);
                if (prefab == null) continue;

                var vis = Instantiate(prefab, pos, Quaternion.identity, transform);
                vis.name = $"Hero_{desiredClass}_{agent.DisplayName}";
                vis.Bind(aiId, pos, flipX);
                vis.SyncFromAgent(agent);
                _visuals[aiId] = vis;

                if (VFXManager.HasInstance)
                {
                    // Foot-pivot hero: register torso center (+1.35Y) so projectiles, VFX, and floating text hit the body!
                    VFXManager.Instance.RegisterHeroPosition(aiId, pos + new Vector3(0f, 1.35f, 0f));
                }
            }
        }

        private void Update()
        {
            if (_diceSpinTimer > 0f && _centerDiceRenderer != null && _diceFaceSprites != null && _diceFaceSprites.Length == 6)
            {
                _diceSpinTimer -= Time.deltaTime;
                if (_diceSpinTimer > 0.35f)
                {
                    int face = Mathf.FloorToInt(Time.time * 18f) % 6;
                    _centerDiceRenderer.sprite = _diceFaceSprites[face];
                    _centerDiceRenderer.transform.localScale = Vector3.one * (1.25f + Mathf.Sin(Time.time * 24f) * 0.16f);
                }
                else
                {
                    _centerDiceRenderer.sprite = _diceFaceSprites[Mathf.Clamp(_finalDiceFace - 1, 0, 5)];
                    _centerDiceRenderer.transform.localScale = Vector3.one * 1.40f;
                }

                if (_diceSpinTimer <= 0f)
                {
                    _centerDiceRenderer.enabled = false;
                }
            }

            if (_activeTelegraphLineCount > 0)
            {
                float pulse = 0.45f + Mathf.Sin(Time.unscaledTime * 9f) * 0.22f;
                Color startCol = new Color(_telegraphBaseColor.r, _telegraphBaseColor.g, _telegraphBaseColor.b, pulse * 0.55f);
                Color endCol = new Color(_telegraphBaseColor.r, _telegraphBaseColor.g, _telegraphBaseColor.b, pulse);
                for (int i = 0; i < _activeTelegraphLineCount && i < _telegraphLines.Length; i++)
                {
                    if (_telegraphLines[i] != null && _telegraphLines[i].enabled)
                    {
                        _telegraphLines[i].startColor = startCol;
                        _telegraphLines[i].endColor = endCol;
                    }
                }
            }
        }

        private void EnsureTelegraphLines()
        {
            if (_telegraphLineMat == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh != null) _telegraphLineMat = new Material(sh);
            }

            for (int i = 0; i < _telegraphLines.Length; i++)
            {
                if (_telegraphLines[i] != null) continue;
                var go = new GameObject($"TelegraphAimLine_{i}");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.065f;
                lr.endWidth = 0.125f;
                lr.numCapVertices = 2;
                lr.sortingOrder = 132;
                if (_telegraphLineMat != null) lr.sharedMaterial = _telegraphLineMat;
                lr.enabled = false;
                _telegraphLines[i] = lr;
            }
        }

        private void HideTelegraphLines()
        {
            _activeTelegraphLineCount = 0;
            for (int i = 0; i < _telegraphLines.Length; i++)
            {
                if (_telegraphLines[i] != null) _telegraphLines[i].enabled = false;
            }
        }

        private void OnCombatTelegraph(CombatActionTelegraphEvent e)
        {
            EnsureVisualsSpawned();
            Color accent = CombatSkillDisplayFormatter.GetActionAccentColor(e.ActionType, e.ReactionTag);
            Sprite skillIcon = SectionController.HasInstance && SectionController.Instance.Database?.SkillIcons != null
                ? SectionController.Instance.Database.SkillIcons.GetActionIcon(e.ActionType)
                : null;
            string targetShort = BuildCompactTargetName(e.ActorAiId, e.TargetAiIds);

            string compactSkill = e.SkillShortName != null && e.SkillShortName.Length > 14
                ? (e.ActionType == CombatActionType.MageChannelCombo ? "Tích Combo" : e.SkillShortName)
                : e.SkillShortName;

            foreach (var kv in _visuals)
            {
                if (kv.Key == e.ActorAiId)
                {
                    kv.Value.SetUnderFootSkillIntent(skillIcon, compactSkill, targetShort, e.ReactionTag, accent, e.IsExecuting);
                }
                else
                {
                    kv.Value.ClearSkillIntentOverhead();
                }
            }

            if (e.IsExecuting)
            {
                HideTelegraphLines();
                return;
            }

            HideTelegraphLines();
            if (!_visuals.TryGetValue(e.ActorAiId, out var actorVis) || e.TargetAiIds == null || e.TargetAiIds.Length == 0)
                return;

            EnsureTelegraphLines();
            _telegraphBaseColor = accent;
            // Ground-plane aim line connecting boots-to-boots across the 2.5D flagstones!
            Vector3 startPos = actorVis.transform.position + new Vector3(0f, 0.08f, -0.05f);
            int lineIdx = 0;

            for (int i = 0; i < e.TargetAiIds.Length && lineIdx < _telegraphLines.Length; i++)
            {
                int tid = e.TargetAiIds[i];
                if (tid == e.ActorAiId) continue;
                if (!_visuals.TryGetValue(tid, out var targetVis)) continue;

                Vector3 endPos = targetVis.transform.position + new Vector3(0f, 0.08f, -0.05f);
                Vector3 dir = (endPos - startPos).normalized;
                Vector3 trimmedStart = startPos + dir * 0.65f;
                Vector3 trimmedEnd = endPos - dir * 0.65f;

                var lr = _telegraphLines[lineIdx++];
                lr.SetPosition(0, trimmedStart);
                lr.SetPosition(1, trimmedEnd);
                lr.startColor = new Color(accent.r, accent.g, accent.b, 0.40f);
                lr.endColor = new Color(accent.r, accent.g, accent.b, 0.72f);
                lr.enabled = true;
            }
            _activeTelegraphLineCount = lineIdx;
        }

        private static string BuildCompactTargetName(int actorAiId, int[] targetIds)
        {
            if (targetIds == null || targetIds.Length == 0 || !SectionController.HasInstance) return string.Empty;
            int enemyCount = 0;
            string firstEnemy = null;
            for (int i = 0; i < targetIds.Length; i++)
            {
                int tid = targetIds[i];
                if (tid == actorAiId) continue;
                enemyCount++;
                if (firstEnemy == null)
                {
                    firstEnemy = SectionController.Instance.GetAgent(tid)?.DisplayName;
                }
            }
            if (enemyCount == 0) return string.Empty;
            return enemyCount == 1 ? (firstEnemy ?? "") : $"{enemyCount} MT";
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            if (e.CurrentPhase != GamePhaseType.Combat)
            {
                HideTelegraphLines();
                foreach (var kv in _visuals) kv.Value.ClearSkillIntentOverhead();
            }
            else
            {
                EnsureVisualsSpawned();
            }
        }

        private void OnRoundEnded(RoundEndedEvent e)
        {
            HideTelegraphLines();
            foreach (var kv in _visuals) kv.Value.ClearSkillIntentOverhead();
        }

        private void OnSectionChanged(SectionChangedEvent e) => EnsureVisualsSpawned();

        private void OnHeroStatsUpdated(HeroStatsUpdatedEvent e)
        {
            EnsureVisualsSpawned();
            if (_visuals.TryGetValue(e.AiId, out var vis) && SectionController.HasInstance)
            {
                vis.SyncFromAgent(SectionController.Instance.GetAgent(e.AiId));
            }
        }

        private void OnHeroDraftUpdated(HeroDraftUpdatedEvent e) => OnHeroStatsUpdated(new HeroStatsUpdatedEvent { AiId = e.AiId });

        private void OnTurnStarted(TurnStartedEvent e)
        {
            foreach (var kv in _visuals)
            {
                kv.Value.SetActiveTurn(kv.Key == e.ActiveAiId);
                if (SectionController.HasInstance)
                {
                    kv.Value.SyncFromAgent(SectionController.Instance.GetAgent(kv.Key));
                }
            }
        }

        private void OnCombatAction(CombatActionExecutedEvent e)
        {
            if (_visuals.TryGetValue(e.ActorAiId, out var actorVis))
            {
                Vector3 targetPos = Vector3.zero;
                if (e.TargetAiIds != null && e.TargetAiIds.Length > 0 && _visuals.TryGetValue(e.TargetAiIds[0], out var targetVis))
                {
                    targetPos = targetVis.transform.position;
                }
                actorVis.PlayCombatAnimation(e.ActionType, targetPos);
            }
        }

        private void OnDamageDealt(DamageDealtEvent e)
        {
            if (_visuals.TryGetValue(e.TargetAiId, out var vis))
            {
                vis.PlayHurtFlash();
            }
        }

        private void OnDiceRolled(DiceRolledEvent e)
        {
            if (_centerDiceRenderer == null) return;
            _centerDiceRenderer.enabled = true;
            _diceSpinTimer = 1.85f;
            if (e.AiOrder != null && e.AiOrder.Length > 0 && e.RollByAiId != null && e.RollByAiId.TryGetValue(e.AiOrder[0], out int topRoll))
            {
                _finalDiceFace = topRoll;
            }
        }

        private void OnChatMessagePosted(ChatMessagePostedEvent e)
        {
            if (e.IsRestoredHistory || e.ChannelId != ChatManager.PublicChannelId || !ChatManager.HasInstance) return;
            var ch = ChatManager.Instance.GetChannel(e.ChannelId);
            if (ch == null || ch.Messages.Count == 0) return;

            var latest = ch.Messages[ch.Messages.Count - 1];
            if (latest.SenderAiId >= 0 && _visuals.TryGetValue(latest.SenderAiId, out var vis))
            {
                bool inCombat = SectionController.HasInstance && SectionController.Instance.CurrentPhase == GamePhaseType.Combat;
                if (inCombat && !vis.IsAlive) return;
                vis.ShowSpeechBubble(latest.Text);
            }
        }

        // Staggered isometric diamond pedestals around Center Shrine (0, -2.25) -> ZERO vertical column overlap!
        private static Vector3 GetFallbackIsoPos(int idx) => idx switch
        {
            0 => new Vector3(-4.09f, -1.62f, 0f),
            1 => new Vector3( 4.09f, -1.62f, 0f),
            2 => new Vector3(-2.21f, -3.67f, 0f),
            _ => new Vector3( 2.21f, -3.67f, 0f)
        };
    }
}
