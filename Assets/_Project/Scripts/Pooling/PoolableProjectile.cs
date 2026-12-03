using System;
using UnityEngine;

namespace AIArena.Pooling
{
    /// <summary>
    /// Poolable 2D pixel projectile that travels smoothly from attacker to target and notifies impact.
    /// </summary>
    public sealed class PoolableProjectile : MonoBehaviour, IPoolable
    {
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private float _speed = 11f;
        [SerializeField] private float _arcHeight = 0.35f;

        private Vector3 _start;
        private Vector3 _target;
        private float _progress;
        private float _duration;
        private bool _active;
        private Action _onImpact;

        public string PoolKey { get; set; }

        public void Launch(Vector3 from, Vector3 to, Color tint, Action onImpact = null, float speedOverride = -1f)
        {
            _start = from;
            _target = to;
            _progress = 0f;
            float spd = speedOverride > 0f ? speedOverride : _speed;
            float dist = Vector3.Distance(from, to);
            _duration = Mathf.Clamp(dist / Mathf.Max(1f, spd), 0.14f, 0.55f);
            _onImpact = onImpact;
            _active = true;

            if (_spriteRenderer == null) _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (_spriteRenderer != null) _spriteRenderer.color = tint;

            Vector3 dir = to - from;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
            transform.position = from;
        }

        public void OnSpawned()
        {
            _active = false;
            _progress = 0f;
            _onImpact = null;
        }

        public void OnDespawned()
        {
            _active = false;
            _onImpact = null;
        }

        private void Update()
        {
            if (!_active) return;

            _progress += Time.deltaTime / _duration;
            float t = Mathf.Clamp01(_progress);
            Vector3 pos = Vector3.Lerp(_start, _target, t);
            pos.y += Mathf.Sin(t * Mathf.PI) * _arcHeight;
            transform.position = pos;

            if (t >= 1f)
            {
                _active = false;
                var cb = _onImpact;
                _onImpact = null;
                cb?.Invoke();
                if (PoolManager.HasInstance && !string.IsNullOrEmpty(PoolKey))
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
