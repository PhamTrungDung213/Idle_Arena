using AIArena.Performance;
using UnityEngine;

namespace AIArena.Pooling
{
    /// <summary>
    /// Poolable ParticleSystem VFX that respects adaptive GPU particle budgets and auto-despawns when done.
    /// </summary>
    public sealed class PoolableVFX : MonoBehaviour, IPoolable
    {
        [SerializeField] private ParticleSystem _particleSystem;
        [SerializeField] private float _fallbackDuration = 1.2f;

        private float _timer;
        private int _baseMaxParticles = 32;
        private bool _initialized;

        public string PoolKey { get; set; }

        private void CacheParticleBase()
        {
            if (_initialized) return;
            if (_particleSystem == null) _particleSystem = GetComponentInChildren<ParticleSystem>();
            if (_particleSystem != null)
            {
                _baseMaxParticles = Mathf.Max(4, _particleSystem.main.maxParticles);
            }
            _initialized = true;
        }

        public void OnSpawned()
        {
            CacheParticleBase();
            _timer = _fallbackDuration;

            if (_particleSystem != null)
            {
                float mult = GraphicsQualityController.HasInstance
                    ? GraphicsQualityController.Instance.ParticleBudgetMultiplier
                    : 1f;
                var main = _particleSystem.main;
                main.maxParticles = Mathf.Max(2, Mathf.RoundToInt(_baseMaxParticles * mult));
                _particleSystem.Clear(true);
                _particleSystem.Play(true);
                _timer = Mathf.Max(_fallbackDuration, main.duration + main.startLifetime.constantMax);
            }
        }

        public void OnDespawned()
        {
            if (_particleSystem != null)
            {
                _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                if (PoolManager.HasInstance)
                {
                    PoolManager.Instance.Despawn(this);
                }
                else
                {
                    gameObject.SetActive(false);
                }
            }
        }
    }
}
