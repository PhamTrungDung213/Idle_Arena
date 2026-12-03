using System;
using AIArena.AI;
using AIArena.Combat;
using AIArena.Data;
using TMPro;
using UnityEngine;

namespace AIArena.Visuals
{
    /// <summary>
    /// Visual representation of one 2.5D isometric Pixelsmith hero standing on its battle pedestal.
    /// Drives PixelsmithSpriteAnimator (Idle/Attack/Skill/Hurt/Death), Y-depth sorting around the
    /// central mossy shrine, Under-Foot Skill Telegraph badge with 128x128 skill icons, Berserk/Combo/Shield
    /// shader auras, and overhead speech bubbles.
    /// </summary>
    public sealed class HeroVisualController : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _heroRenderer;
        [SerializeField] private SpriteRenderer _groundShadowRenderer;
        [SerializeField] private SpriteRenderer _shieldRingRenderer;
        [SerializeField] private SpriteRenderer _turnIndicatorRenderer;
        [SerializeField] private HeroShaderFXController _shaderFx;
        [SerializeField] private PixelsmithSpriteAnimator _spriteAnimator;
        [SerializeField] private UnderFootSkillBadgeView _underFootBadge;
        [SerializeField] private TMP_Text _overheadLabel;
        [SerializeField] private HeroSpeechBubbleView _speechBubble;

        private Vector3 _homePos;
        private Vector3 _lungeTarget;
        private float _lungeTimer;
        private float _bobPhase;
        private bool _isAlive = true;
        private bool _wasAlive = true;
        private bool _isActiveTurn;
        private bool _hasActiveSkillIntent;
        private string _persistentStateTag = string.Empty;
        private Sprite _persistentStateIcon;
        private HeroClassType _boundClass = (HeroClassType)(-1);

        public int AiId { get; private set; }
        public bool IsAlive => _isAlive;
        public HeroClassType BoundClass => _boundClass;
        public PixelsmithSpriteAnimator SpriteAnimator => _spriteAnimator;
        public UnderFootSkillBadgeView UnderFootBadge => _underFootBadge;

        public void Bind(int aiId, Vector3 homePos, bool flipX)
        {
            AiId = aiId;
            _homePos = homePos;
            transform.position = homePos;
            _bobPhase = aiId * 1.4f;
            _isAlive = true;
            _wasAlive = true;

            if (_heroRenderer != null) _heroRenderer.flipX = flipX;
            if (_shieldRingRenderer != null) _shieldRingRenderer.enabled = false;
            if (_turnIndicatorRenderer != null) _turnIndicatorRenderer.enabled = false;
            if (_underFootBadge != null)
            {
                // Left-side heroes (flipX=false) expand badge outward-left; right-side heroes expand outward-right!
                _underFootBadge.SetOutwardAlignment(expandLeft: !flipX);
                _underFootBadge.Hide();
            }
            if (_spriteAnimator != null) _spriteAnimator.ResetAlive();
            UpdateDepthSorting();
        }

        public void SyncFromAgent(AIAgent agent)
        {
            if (agent == null) return;
            IHeroReadOnlyView hero = agent.Hero;
            bool nowAlive = hero.IsAlive;
            _boundClass = hero.ClassType;

            if (_spriteAnimator != null && hero.ClassConfig != null && hero.ClassConfig.AnimationSet != null)
            {
                _spriteAnimator.SetAnimationSet(hero.ClassConfig.AnimationSet);
                if (!nowAlive && _wasAlive)
                {
                    _spriteAnimator.PlayDeath();
                }
                else if (!nowAlive)
                {
                    _spriteAnimator.PlayDeath(instantHold: true);
                }
                else if (nowAlive && !_wasAlive)
                {
                    _spriteAnimator.ResetAlive();
                }
            }
            else if (_heroRenderer != null && hero.ClassConfig != null && hero.ClassConfig.HeroSprite != null)
            {
                _heroRenderer.sprite = hero.ClassConfig.HeroSprite;
            }

            _wasAlive = nowAlive;
            _isAlive = nowAlive;

            if (_groundShadowRenderer != null)
            {
                _groundShadowRenderer.enabled = !hero.IsEliminatedThisRound;
                _groundShadowRenderer.transform.localScale = nowAlive
                    ? new Vector3(1.15f, 0.42f, 1f)
                    : new Vector3(1.55f, 0.38f, 1f);
            }

            if (_shieldRingRenderer != null)
            {
                _shieldRingRenderer.enabled = hero.IsShieldActive && hero.IsAlive;
            }

            if (_shaderFx != null)
            {
                // Keep fallen KO sprites gently desaturated (not ugly flat grey!) so the fallen pose reads clearly
                _shaderFx.SetDeadGrayscale(!hero.IsAlive && _spriteAnimator == null);

                if (!hero.IsAlive)
                {
                    _shaderFx.SetAura(0f, Color.clear);
                }
                else if (hero.IsBerserk)
                {
                    _shaderFx.SetAura(0.95f, new Color(1f, 0.22f, 0.15f));
                }
                else if (hero.IsChannelingCombo)
                {
                    _shaderFx.SetAura(0.95f, new Color(0.75f, 0.35f, 1f));
                }
                else if (hero.IsShieldActive)
                {
                    _shaderFx.SetAura(0.85f, new Color(0.35f, 0.9f, 1f));
                }
                else if (_isActiveTurn)
                {
                    _shaderFx.SetAura(0.65f, new Color(1f, 0.92f, 0.35f));
                }
                else
                {
                    _shaderFx.SetAura(0f, Color.clear);
                }

                WeaponConfig w = hero.Inventory.EquippedWeapon;
                if (hero.IsAlive && w != null && hero.IsWeaponClassMatched && w.Rarity >= ItemRarity.Epic)
                {
                    Color c = w.Rarity == ItemRarity.Legendary
                        ? new Color(1f, 0.82f, 0.18f)
                        : new Color(0.78f, 0.38f, 1f);
                    _shaderFx.SetRarityShimmer(w.Rarity == ItemRarity.Legendary ? 1f : 0.6f, c);
                }
                else
                {
                    _shaderFx.SetRarityShimmer(0f, Color.clear);
                }
            }

            _persistentStateIcon = null;
            if (hero.IsEliminatedThisRound)
                _persistentStateTag = "<color=#FF5C6C>[LOẠI H1]</color>";
            else if (!hero.IsAlive)
                _persistentStateTag = "<color=#9E93A8>Gục (KO)</color>";
            else if (hero.IsChannelingCombo)
                _persistentStateTag = "<color=#C066FF>Tích Combo!</color>";
            else if (hero.IsBerserk)
                _persistentStateTag = "<color=#FF4C3B>Cuồng Loạn!</color>";
            else
                // Keep floor clutter-free while idle (Shield duration is already shown cleanly on Corner HUD Skill Icon!)
                _persistentStateTag = string.Empty;

            if (!hero.IsAlive) _hasActiveSkillIntent = false;
            RefreshUnderFootDisplay();
        }

        /// <summary>
        /// Displays the upcoming or active skill RIGHT BENEATH the hero's boots with its 128x128 RPG icon,
        /// target name, and optional elemental reaction tag (e.g., [BỐC HƠI!], [QUÁ TẢI!]).
        /// </summary>
        public void SetUnderFootSkillIntent(
            Sprite skillIcon,
            string skillShortName,
            string targetShortName,
            string reactionTag,
            Color accent,
            bool isExecuting)
        {
            if (!_isAlive || string.IsNullOrEmpty(skillShortName))
            {
                ClearSkillIntentOverhead();
                return;
            }

            _hasActiveSkillIntent = true;
            string hex = ColorUtility.ToHtmlStringRGB(accent);
            string arrowTarget = string.IsNullOrEmpty(targetShortName) ? "" : $" → {targetShortName}";
            string react = string.IsNullOrEmpty(reactionTag) ? "" : $" {reactionTag}";
            string markup = isExecuting
                ? $"<color=#{hex}><b>{skillShortName}!</b></color>{react}"
                : $"<color=#{hex}><b>{skillShortName}</b></color>{arrowTarget}{react}";

            if (_underFootBadge != null)
            {
                _underFootBadge.ShowSkillIntent(skillIcon, markup, accent, isExecuting);
            }
            if (_overheadLabel != null)
            {
                _overheadLabel.text = _underFootBadge == null ? markup : string.Empty;
            }
        }

        // Legacy signature retained cleanly for backward compatibility with any tests/callers.
        public void SetSkillIntentOverhead(string skillShortName, string reactionTag, Color accent, bool isExecuting)
        {
            SetUnderFootSkillIntent(null, skillShortName, null, reactionTag, accent, isExecuting);
        }

        public void ClearSkillIntentOverhead()
        {
            if (!_hasActiveSkillIntent) return;
            _hasActiveSkillIntent = false;
            RefreshUnderFootDisplay();
        }

        private void RefreshUnderFootDisplay()
        {
            if (_hasActiveSkillIntent) return;

            if (_underFootBadge != null)
            {
                if (!string.IsNullOrEmpty(_persistentStateTag))
                    _underFootBadge.ShowStatusTag(_persistentStateTag, _persistentStateIcon);
                else
                    _underFootBadge.Hide();
            }

            if (_overheadLabel != null)
            {
                _overheadLabel.text = _underFootBadge == null ? _persistentStateTag : string.Empty;
            }
        }

        public void SetActiveTurn(bool active)
        {
            _isActiveTurn = active;
            if (!active) ClearSkillIntentOverhead();
            if (_turnIndicatorRenderer != null) _turnIndicatorRenderer.enabled = active && _isAlive;
        }

        public void PlayCombatAnimation(CombatActionType actionType, Vector3 towardPos, Action onHit = null)
        {
            if (!_isAlive) return;

            bool isBasic = actionType == CombatActionType.BasicAttack;
            bool isSelfCast = actionType == CombatActionType.PaladinRaiseShield
                              || actionType == CombatActionType.MageHealTarget
                              || actionType == CombatActionType.PaladinHealTarget
                              || actionType == CombatActionType.MageChannelCombo;

            if (!isSelfCast)
            {
                PlayAttackLunge(towardPos);
            }

            if (_spriteAnimator != null)
            {
                if (isBasic)
                    _spriteAnimator.PlayAttack(onHit);
                else
                    _spriteAnimator.PlaySkill(onHit);
            }
            else
            {
                onHit?.Invoke();
            }
        }

        public void PlayAttackLunge(Vector3 towardPos)
        {
            Vector3 delta = towardPos - _homePos;
            Vector3 dir = delta.sqrMagnitude > 0.01f ? delta.normalized : Vector3.right;
            _lungeTarget = _homePos + dir * 0.72f;
            _lungeTimer = 0.30f;
        }

        public void PlayHurtFlash()
        {
            _shaderFx?.TriggerHitFlash(Color.white, 0.16f);
            if (_isAlive && _spriteAnimator != null)
            {
                _spriteAnimator.PlayHurt();
            }
        }

        public void ShowSpeechBubble(string text)
        {
            if (_speechBubble != null)
            {
                _speechBubble.ShowMessage(text);
            }
        }

        public void UpdateDepthSorting()
        {
            // True 2.5D Isometric Y-Depth Sorting: lower Y (closer to foreground) renders IN FRONT of higher Y!
            // Shrine at y = -0.60 sits at sortingOrder = 106; Back heroes (y = +0.58) at 94 (behind shrine);
            // Front heroes (y = -1.78) at 118 (in front of shrine)!
            int baseOrder = 100 - Mathf.RoundToInt(transform.position.y * 10f);
            if (_heroRenderer != null) _heroRenderer.sortingOrder = baseOrder;
            if (_groundShadowRenderer != null) _groundShadowRenderer.sortingOrder = baseOrder - 2;
            if (_shieldRingRenderer != null) _shieldRingRenderer.sortingOrder = baseOrder - 1;
            if (_turnIndicatorRenderer != null) _turnIndicatorRenderer.sortingOrder = baseOrder + 5;
        }

        private void Update()
        {
            Vector3 pos = _homePos;
            if (_lungeTimer > 0f)
            {
                _lungeTimer = Mathf.Max(0f, _lungeTimer - Time.deltaTime);
                float t = Mathf.Sin((_lungeTimer / 0.30f) * Mathf.PI);
                pos = Vector3.Lerp(_homePos, _lungeTarget, t);
            }
            else if (_isAlive && _spriteAnimator == null)
            {
                // Fallback bob ONLY when no PixelsmithSpriteAnimator is present (Pixelsmith Idle anim already breathes cleanly!)
                _bobPhase += Time.deltaTime * 3.4f;
                pos.y += Mathf.Sin(_bobPhase) * 0.045f;
            }

            transform.position = pos;
            UpdateDepthSorting();

            if (_shieldRingRenderer != null && _shieldRingRenderer.enabled)
            {
                _shieldRingRenderer.transform.Rotate(0f, 0f, 42f * Time.deltaTime);
            }
        }
    }
}
