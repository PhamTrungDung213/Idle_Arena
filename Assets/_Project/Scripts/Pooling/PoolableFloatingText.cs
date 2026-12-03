using TMPro;
using UnityEngine;

namespace AIArena.Pooling
{
    /// <summary>
    /// Poolable floating combat number / status popup rendered crisply in world space.
    /// </summary>
    public sealed class PoolableFloatingText : MonoBehaviour, IPoolable
    {
        [SerializeField] private TMP_Text _text;
        [SerializeField] private float _lifetime = 0.95f;
        [SerializeField] private float _riseSpeed = 1.15f;

        private float _elapsed;
        private Color _baseColor;
        private bool _running;

        public string PoolKey { get; set; }

        public void Show(string message, Color color, float scale = 1f)
        {
            if (_text == null) _text = GetComponentInChildren<TMP_Text>();
            if (_text != null)
            {
                _text.text = message;
                _text.color = color;
                _text.fontStyle = FontStyles.Bold;
                _text.outlineWidth = 0.28f;
                _text.outlineColor = new Color32(10, 8, 16, 235);
            }
            _baseColor = color;
            transform.localScale = Vector3.one * scale;
            _elapsed = 0f;
            _running = true;
        }

        public void OnSpawned()
        {
            _elapsed = 0f;
            _running = false;
            transform.localScale = Vector3.one;
        }

        public void OnDespawned()
        {
            _running = false;
        }

        private void Update()
        {
            if (!_running) return;

            _elapsed += Time.deltaTime;
            transform.position += Vector3.up * (_riseSpeed * Time.deltaTime);

            float alpha = 1f - Mathf.Clamp01((_elapsed - _lifetime * 0.45f) / (_lifetime * 0.55f));
            if (_text != null)
            {
                Color c = _baseColor;
                c.a = alpha;
                _text.color = c;
            }

            if (_elapsed >= _lifetime)
            {
                _running = false;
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
