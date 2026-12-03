using System;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Visuals
{
    public enum HeroAnimState
    {
        Idle,
        Attack,
        Skill,
        Hurt,
        Death
    }

    /// <summary>
    /// Frame-accurate sprite-sheet animator for Pixelsmith exports (exact per-frame duration_ms,
    /// hold-extremes, hit-stop, and "hit"/"land" frame event callbacks).
    /// Respects Time.deltaTime so combat speed multipliers (1x/2x/5x) stay in perfect sync.
    /// </summary>
    public sealed class PixelsmithSpriteAnimator : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _targetRenderer;
        [SerializeField] private HeroAnimationSetSO _animationSet;

        private HeroAnimState _currentState = HeroAnimState.Idle;
        private PixelsmithAnimClip _activeClip;
        private int _frameIndex;
        private float _frameTimer;
        private bool _isDead;
        private Action _pendingHitCallback;
        private Action _pendingLandCallback;

        public HeroAnimationSetSO AnimationSet => _animationSet;
        public HeroAnimState CurrentState => _currentState;
        public int CurrentFrameIndex => _frameIndex;

        public void Wire(SpriteRenderer renderer, HeroAnimationSetSO animSet)
        {
            _targetRenderer = renderer;
            _animationSet = animSet;
            ApplyInitialFrame();
        }

        public void SetAnimationSet(HeroAnimationSetSO animSet)
        {
            if (animSet == null || _animationSet == animSet) return;
            _animationSet = animSet;
            if (_isDead)
            {
                PlayClip(HeroAnimState.Death, _animationSet.Death, snapToEnd: true);
            }
            else
            {
                PlayIdle(forceRestart: true);
            }
        }

        private void Awake()
        {
            if (_targetRenderer == null) _targetRenderer = GetComponent<SpriteRenderer>();
            ApplyInitialFrame();
        }

        private void OnEnable()
        {
            if (_activeClip == null && _animationSet != null)
            {
                PlayIdle(forceRestart: true);
            }
        }

        private void ApplyInitialFrame()
        {
            if (_animationSet == null || _targetRenderer == null) return;
            if (_animationSet.DefaultIdleSprite != null)
            {
                _targetRenderer.sprite = _animationSet.DefaultIdleSprite;
            }
            _activeClip = _animationSet.Idle;
            _currentState = HeroAnimState.Idle;
            _frameIndex = 0;
            _frameTimer = 0f;
        }

        public void ResetAlive()
        {
            _isDead = false;
            PlayIdle(forceRestart: true);
        }

        public void PlayIdle(bool forceRestart = false)
        {
            if (_animationSet == null || !_animationSet.Idle.IsValid) return;
            if (!forceRestart && _currentState == HeroAnimState.Idle && _activeClip == _animationSet.Idle) return;
            _isDead = false;
            PlayClip(HeroAnimState.Idle, _animationSet.Idle);
        }

        public void PlayAttack(Action onHit = null)
        {
            if (_isDead || _animationSet == null || !_animationSet.Attack.IsValid) return;
            _pendingHitCallback = onHit;
            PlayClip(HeroAnimState.Attack, _animationSet.Attack);
        }

        public void PlaySkill(Action onHit = null)
        {
            if (_isDead || _animationSet == null || !_animationSet.Skill.IsValid) return;
            _pendingHitCallback = onHit;
            PlayClip(HeroAnimState.Skill, _animationSet.Skill);
        }

        public void PlayHurt()
        {
            if (_isDead || _animationSet == null || !_animationSet.Hurt.IsValid) return;
            // Don't interrupt an active attack/skill mid-swing unless needed; quick hurt reacts cleanly when idle/hurt.
            PlayClip(HeroAnimState.Hurt, _animationSet.Hurt);
        }

        public void PlayDeath(Action onLand = null, bool instantHold = false)
        {
            if (_animationSet == null || !_animationSet.Death.IsValid) return;
            if (_isDead && _currentState == HeroAnimState.Death) return;
            _isDead = true;
            _pendingLandCallback = onLand;
            PlayClip(HeroAnimState.Death, _animationSet.Death, snapToEnd: instantHold);
        }

        private void PlayClip(HeroAnimState state, PixelsmithAnimClip clip, bool snapToEnd = false)
        {
            if (clip == null || !clip.IsValid) return;
            _currentState = state;
            _activeClip = clip;
            _frameIndex = snapToEnd ? clip.Frames.Length - 1 : 0;
            _frameTimer = 0f;
            ApplyCurrentSprite();
            if (!snapToEnd)
            {
                DispatchFrameEvents(_frameIndex);
            }
        }

        private void Update()
        {
            if (_activeClip == null || !_activeClip.IsValid) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Clamp large frame spikes so one-shot animations never skip past key impact frames cleanly.
            _frameTimer += Mathf.Min(dt, 0.10f);
            float dur = _activeClip.GetFrameDuration(_frameIndex);
            if (_frameTimer < dur) return;

            _frameTimer -= dur;
            int next = _frameIndex + 1;

            if (next < _activeClip.Frames.Length)
            {
                _frameIndex = next;
                ApplyCurrentSprite();
                DispatchFrameEvents(_frameIndex);
            }
            else if (_activeClip.Loop)
            {
                _frameIndex = 0;
                ApplyCurrentSprite();
                DispatchFrameEvents(0);
            }
            else
            {
                // Non-looping clip finished: hold final frame if Death, otherwise return seamlessly to Idle!
                if (_currentState == HeroAnimState.Death)
                {
                    _frameIndex = _activeClip.Frames.Length - 1;
                    ApplyCurrentSprite();
                }
                else
                {
                    PlayIdle(forceRestart: true);
                }
            }
        }

        private void ApplyCurrentSprite()
        {
            if (_targetRenderer == null || _activeClip == null || !_activeClip.IsValid) return;
            int idx = Mathf.Clamp(_frameIndex, 0, _activeClip.Frames.Length - 1);
            if (_activeClip.Frames[idx] != null)
            {
                _targetRenderer.sprite = _activeClip.Frames[idx];
            }
        }

        private void DispatchFrameEvents(int frameIdx)
        {
            if (_activeClip?.Events == null || _activeClip.Events.Length == 0) return;
            for (int i = 0; i < _activeClip.Events.Length; i++)
            {
                if (_activeClip.Events[i].FrameIndex != frameIdx) continue;
                string ev = _activeClip.Events[i].EventName;
                if (ev == "hit" && _pendingHitCallback != null)
                {
                    var cb = _pendingHitCallback;
                    _pendingHitCallback = null;
                    cb.Invoke();
                }
                else if (ev == "land" && _pendingLandCallback != null)
                {
                    var cb = _pendingLandCallback;
                    _pendingLandCallback = null;
                    cb.Invoke();
                }
            }
        }
    }
}
