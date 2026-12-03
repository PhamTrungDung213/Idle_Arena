using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;
using AIArena.Performance;
using AIArena.Pooling;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace AIArena.Visuals
{
    /// <summary>
    /// Decoupled VFXManager Singleton orchestrating pooled Particle VFX, Projectiles, Floating Combat Text,
    /// and dGPU Dynamic 2D FX Light flashes via EventBus.
    /// </summary>
    public sealed class VFXManager : MonoSingleton<VFXManager>
    {
        [SerializeField] private VFXLibraryConfig _library;
        [SerializeField] private Light2D _fxFlashLight;

        private readonly Dictionary<int, Vector3> _heroPositions = new();
        private float _lightFlashTimer;

        public void SetLibrary(VFXLibraryConfig library, Light2D fxFlashLight = null)
        {
            _library = library;
            if (fxFlashLight != null) _fxFlashLight = fxFlashLight;
            RegisterPools();
        }

        public void RegisterHeroPosition(int aiId, Vector3 worldPos)
        {
            _heroPositions[aiId] = worldPos;
        }

        public Vector3 GetHeroPosition(int aiId)
        {
            return _heroPositions.TryGetValue(aiId, out var p) ? p : Vector3.zero;
        }

        protected override void OnSingletonAwake()
        {
            RegisterPools();
            var bus = EventBus.Instance;
            bus.Subscribe<CombatActionExecutedEvent>(OnCombatAction);
            bus.Subscribe<DamageDealtEvent>(OnDamageDealt);
            bus.Subscribe<HealAppliedEvent>(OnHealApplied);
            bus.Subscribe<WeaponDroppedEvent>(OnWeaponDropped);
            bus.Subscribe<SectionVictoryEvent>(OnSectionVictory);
            bus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Subscribe<DiplomacyPactChangedEvent>(OnDiplomacyPactChanged);
            bus.Subscribe<DiplomacyBetrayalEvent>(OnDiplomacyBetrayal);
            bus.Subscribe<WantedStatusChangedEvent>(OnWantedStatusChanged);
        }

        protected override void OnDestroy()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<CombatActionExecutedEvent>(OnCombatAction);
            bus.Unsubscribe<DamageDealtEvent>(OnDamageDealt);
            bus.Unsubscribe<HealAppliedEvent>(OnHealApplied);
            bus.Unsubscribe<WeaponDroppedEvent>(OnWeaponDropped);
            bus.Unsubscribe<SectionVictoryEvent>(OnSectionVictory);
            bus.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Unsubscribe<DiplomacyPactChangedEvent>(OnDiplomacyPactChanged);
            bus.Unsubscribe<DiplomacyBetrayalEvent>(OnDiplomacyBetrayal);
            bus.Unsubscribe<WantedStatusChangedEvent>(OnWantedStatusChanged);
            base.OnDestroy();
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            if (e.CurrentPhase != GamePhaseType.Combat && PoolManager.HasInstance)
            {
                PoolManager.Instance.DespawnAll("Projectile_Arrow");
                PoolManager.Instance.DespawnAll("Projectile_Fire");
                PoolManager.Instance.DespawnAll("Projectile_Water");
                PoolManager.Instance.DespawnAll("Projectile_Bolt");
            }
        }

        private void RegisterPools()
        {
            if (_library == null || !PoolManager.HasInstance) return;
            for (int i = 0; i < _library.Entries.Count; i++)
            {
                var entry = _library.Entries[i];
                if (entry.Prefab == null || string.IsNullOrEmpty(entry.Key)) continue;
                // Prefer the IPoolable component (PoolableProjectile / PoolableVFX / PoolableFloatingText)
                // instead of Transform so PoolKey & OnSpawned/Despawn match cleanly!
                Component comp = (entry.Prefab.GetComponent<IPoolable>() as Component) ?? entry.Prefab.transform;
                PoolManager.Instance.RegisterPrefab(entry.Key, comp, Mathf.Max(2, entry.PrewarmCount));
            }
        }

        private void Update()
        {
            if (_lightFlashTimer > 0f && _fxFlashLight != null)
            {
                _lightFlashTimer -= Time.deltaTime;
                _fxFlashLight.intensity = Mathf.Clamp01(_lightFlashTimer / 0.25f) * 1.4f;
            }
        }

        public void SpawnVfx(string key, Vector3 pos)
        {
            if (!PoolManager.HasInstance) return;
            PoolManager.Instance.Spawn<PoolableVFX>(key, pos, Quaternion.identity);
        }

        public void SpawnFloatingText(Vector3 pos, string text, Color color, float scale = 1f)
        {
            if (!PoolManager.HasInstance) return;
            Vector3 jitter = new Vector3(Random.Range(-0.25f, 0.25f), 0.7f + Random.Range(0f, 0.2f), 0f);
            var ft = PoolManager.Instance.Spawn<PoolableFloatingText>("FloatingText", pos + jitter, Quaternion.identity);
            if (ft != null) ft.Show(text, color, scale);
        }

        private void PulseDynamicLight(Vector3 pos, Color color)
        {
            if (_fxFlashLight == null) return;
            if (GraphicsQualityController.HasInstance && !GraphicsQualityController.Instance.ActivePreset.EnableDynamic2DLights)
            {
                return;
            }
            _fxFlashLight.transform.position = pos;
            _fxFlashLight.color = color;
            _lightFlashTimer = 0.28f;
        }

        private void OnCombatAction(CombatActionExecutedEvent e)
        {
            Vector3 from = GetHeroPosition(e.ActorAiId);
            if (e.ActionType == CombatActionType.PaladinRaiseShield)
            {
                SpawnVfx("VFX_ShieldDome", from);
                PulseDynamicLight(from, new Color(0.45f, 0.9f, 1f));
                return;
            }

            if (e.TargetAiIds == null || e.TargetAiIds.Length == 0) return;

            for (int i = 0; i < e.TargetAiIds.Length; i++)
            {
                Vector3 to = GetHeroPosition(e.TargetAiIds[i]);
                switch (e.ActionType)
                {
                    case CombatActionType.ArcherMultiShot:
                    case CombatActionType.ArcherSnipeShot:
                        LaunchProjectile("Projectile_Arrow", from, to, new Color(0.6f, 1f, 0.55f), "VFX_Slash");
                        break;
                    case CombatActionType.ArcherMarkedShot:
                        LaunchProjectile("Projectile_Arrow", from, to, new Color(1f, 0.55f, 0.20f), "VFX_FireBurst");
                        PulseDynamicLight(to, new Color(1f, 0.45f, 0.2f));
                        break;
                    case CombatActionType.WarriorShieldBreaker:
                        SpawnVfx("VFX_BerserkAura", from);
                        SpawnVfx("VFX_ShieldExplode", to);
                        PulseDynamicLight(to, new Color(1f, 0.42f, 0.16f));
                        break;
                    case CombatActionType.PaladinShieldBash:
                        SpawnVfx("VFX_ShieldDome", from);
                        SpawnVfx("VFX_Slash", to);
                        PulseDynamicLight(to, new Color(1f, 0.86f, 0.32f));
                        break;
                    case CombatActionType.MageCastFire:
                        LaunchProjectile("Projectile_Fire", from, to, new Color(1f, 0.45f, 0.15f), "VFX_FireBurst");
                        PulseDynamicLight(to, new Color(1f, 0.45f, 0.1f));
                        break;
                    case CombatActionType.MageCastWater:
                        LaunchProjectile("Projectile_Water", from, to, new Color(0.25f, 0.75f, 1f), "VFX_WaterSplash");
                        PulseDynamicLight(to, new Color(0.25f, 0.8f, 1f));
                        break;
                    case CombatActionType.MageCastLightning:
                        LaunchProjectile("Projectile_Bolt", from, to, new Color(1f, 0.95f, 0.35f), "VFX_Lightning");
                        PulseDynamicLight(to, new Color(1f, 0.95f, 0.4f));
                        break;
                    case CombatActionType.MageChannelCombo:
                        SpawnVfx("VFX_ComboNova", to);
                        PulseDynamicLight(to, new Color(0.85f, 0.45f, 1f));
                        break;
                    case CombatActionType.WarriorSplitAttack:
                        SpawnVfx("VFX_BerserkAura", from);
                        SpawnVfx("VFX_Slash", to);
                        break;
                    case CombatActionType.MageHealTarget:
                    case CombatActionType.PaladinHealTarget:
                        SpawnVfx("VFX_Heal", to);
                        break;
                    default:
                        SpawnVfx("VFX_Slash", to);
                        break;
                }
            }
        }

        private void LaunchProjectile(string key, Vector3 from, Vector3 to, Color tint, string impactVfx)
        {
            if (!PoolManager.HasInstance) return;
            var proj = PoolManager.Instance.Spawn<PoolableProjectile>(key, from, Quaternion.identity);
            if (proj != null)
            {
                proj.Launch(from, to, tint, () => SpawnVfx(impactVfx, to));
            }
            else
            {
                SpawnVfx(impactVfx, to);
            }
        }

        private void OnDamageDealt(DamageDealtEvent e)
        {
            Vector3 pos = GetHeroPosition(e.TargetAiId);
            if (e.Amount == 0 && e.HitShield)
            {
                SpawnVfx("VFX_ShieldDome", pos);
                SpawnFloatingText(pos, "Đỡ Đòn!", new Color(0.55f, 0.92f, 1f), 1.25f);
                PulseDynamicLight(pos, new Color(0.5f, 0.9f, 1f));
                return;
            }
            if (e.IsShieldDetonation)
            {
                SpawnVfx("VFX_ShieldExplode", pos);
                SpawnFloatingText(pos, $"Nổ -{e.Amount}!", new Color(1f, 0.85f, 0.2f), 1.35f);
                PulseDynamicLight(pos, new Color(1f, 0.85f, 0.25f));
                return;
            }

            Color col = e.IsCritical ? new Color(1f, 0.85f, 0.15f) : (e.IsCombo ? new Color(0.9f, 0.45f, 1f) : new Color(1f, 0.38f, 0.38f));
            string prefix = !string.IsNullOrEmpty(e.Label) ? $"{e.Label} " : "";
            string suffix = e.IsCritical ? "!" : "";
            SpawnFloatingText(pos, $"{prefix}-{e.Amount}{suffix}", col, e.IsCritical || e.IsCombo ? 1.25f : 1.0f);
        }

        private void OnHealApplied(HealAppliedEvent e)
        {
            Vector3 pos = GetHeroPosition(e.TargetAiId);
            SpawnVfx("VFX_Heal", pos);
            SpawnFloatingText(pos, $"+{e.Amount} HP", new Color(0.35f, 1f, 0.45f), 1.0f);
        }

        private void OnWeaponDropped(WeaponDroppedEvent e)
        {
            if (e.Rarity == ItemRarity.Legendary)
            {
                Vector3 pos = GetHeroPosition(e.AiId);
                SpawnVfx("VFX_LegendaryDrop", pos);
                SpawnFloatingText(pos, "[Huyền Thoại!]", new Color(1f, 0.85f, 0.15f), 1.3f);
            }
        }

        private void OnSectionVictory(SectionVictoryEvent e)
        {
            Vector3 pos = GetHeroPosition(e.WinnerAiId);
            SpawnVfx("VFX_LegendaryDrop", pos);
            SpawnFloatingText(pos, "Quán Quân +10 VCoin!", new Color(1f, 0.9f, 0.2f), 1.35f);
        }

        private void OnDiplomacyPactChanged(DiplomacyPactChangedEvent e)
        {
            if (e.Status != PactStatus.Active) return;
            string label = e.Type == PactType.Alliance ? "Liên Minh!" : "Đình Chiến!";
            Color col = e.Type == PactType.Alliance ? new Color(0.97f, 0.84f, 0.36f) : new Color(0.36f, 0.88f, 0.92f);
            SpawnFloatingText(GetHeroPosition(e.AiA), label, col, 1.2f);
            SpawnFloatingText(GetHeroPosition(e.AiB), label, col, 1.2f);
        }

        private void OnDiplomacyBetrayal(DiplomacyBetrayalEvent e)
        {
            Vector3 pos = GetHeroPosition(e.BetrayerAiId);
            SpawnFloatingText(pos, "Phản Bội!", new Color(1f, 0.22f, 0.28f), 1.4f);
            PulseDynamicLight(pos, new Color(1f, 0.18f, 0.24f));
        }

        private void OnWantedStatusChanged(WantedStatusChangedEvent e)
        {
            if (e.IsWanted)
            {
                SpawnFloatingText(GetHeroPosition(e.AiId), "Truy Nã!", new Color(1f, 0.30f, 0.34f), 1.25f);
            }
            else if (e.ClaimedByAiId >= 0 && e.BountyCoin > 0)
            {
                SpawnFloatingText(GetHeroPosition(e.ClaimedByAiId), $"+{e.BountyCoin}C Truy Nã!", new Color(1f, 0.86f, 0.28f), 1.3f);
            }
        }
    }
}
