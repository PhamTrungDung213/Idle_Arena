using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AIArena.UI
{
    /// <summary>
    /// Controls the in-game Left-Side Docked Resizable Chat Panel (full scene height below TopBar,
    /// horizontally resizable via its right-edge splitter handle) with optional floating fallback.
    /// Zero external browser or web server overhead.
    /// </summary>
    public sealed class FloatingWindowController : MonoBehaviour, IPointerDownHandler
    {
        private const float TopBarReservePx = 38f;

        [SerializeField] private RectTransform _windowRect;
        [SerializeField] private Canvas _rootCanvas;
        [SerializeField] private Vector2 _minSize = new Vector2(172f, 170f);
        [SerializeField] private Vector2 _maxSize = new Vector2(380f, 1200f);
        [SerializeField] private bool _dockLeftFullHeight = true;
        [SerializeField] private float _defaultDockedWidth = 224f;

        private bool _hasUserMoved;
        private float _currentDockedWidth;
        private float _topAnchorY = 0.942f;

        public bool IsOpen => _windowRect != null && _windowRect.gameObject.activeSelf;
        public RectTransform WindowRect => _windowRect;
        public bool IsDockedLeft => _dockLeftFullHeight;
        public float CurrentDockedWidth => _currentDockedWidth > 0f ? _currentDockedWidth : _defaultDockedWidth;

        public event Action<bool, float> OnDockStateChanged;

        public void Wire(RectTransform windowRect, Vector2 minSize, Vector2 maxSize, bool dockLeftFullHeight = true, float defaultDockedWidth = 232f)
        {
            _windowRect = windowRect;
            _minSize = minSize;
            _maxSize = maxSize;
            _dockLeftFullHeight = dockLeftFullHeight;
            _defaultDockedWidth = defaultDockedWidth;
            _currentDockedWidth = defaultDockedWidth;
        }

        private void Awake()
        {
            if (_currentDockedWidth <= 0f) _currentDockedWidth = _defaultDockedWidth;
        }

        private Canvas ResolveCanvas()
        {
            if (_rootCanvas == null) _rootCanvas = GetComponentInParent<Canvas>();
            return _rootCanvas;
        }

        public void SetTopAnchor(float topAnchorY)
        {
            _topAnchorY = Mathf.Clamp(topAnchorY, 0.5f, 1f);
            if (_dockLeftFullHeight && _windowRect != null)
            {
                ApplyLeftDockGeometry();
            }
        }

        public void SetDockedWidth(float width)
        {
            Vector2 parentSize = GetParentSize();
            float maxW = Mathf.Min(_maxSize.x, Mathf.Max(320f, parentSize.x * 0.45f));
            _currentDockedWidth = Mathf.Clamp(width, _minSize.x, maxW);
            if (_dockLeftFullHeight && _windowRect != null)
            {
                ApplyLeftDockGeometry();
                OnDockStateChanged?.Invoke(IsOpen, IsOpen ? _currentDockedWidth : 0f);
            }
        }

        public void SyncVisualWidthWithoutNotify(float width)
        {
            if (!_dockLeftFullHeight || _windowRect == null) return;
            _currentDockedWidth = Mathf.Clamp(width, _minSize.x, _maxSize.x);
            _windowRect.anchorMin = new Vector2(0f, 0f);
            _windowRect.anchorMax = new Vector2(0f, _topAnchorY);
            _windowRect.pivot = new Vector2(0f, 0.5f);
            _windowRect.offsetMin = Vector2.zero;
            _windowRect.offsetMax = new Vector2(_currentDockedWidth, 0f);
        }

        public void SetOpen(bool open)
        {
            if (_windowRect == null) return;
            _windowRect.gameObject.SetActive(open);
            if (open)
            {
                if (_dockLeftFullHeight)
                {
                    if (_currentDockedWidth <= 0f) _currentDockedWidth = _defaultDockedWidth;
                    ApplyLeftDockGeometry();
                }
                else if (!_hasUserMoved)
                {
                    CenterInsideParent();
                }
                else
                {
                    ClampInsideParent();
                }
                BringToFront();
            }

            OnDockStateChanged?.Invoke(open, open ? CurrentDockedWidth : 0f);
        }

        private void ApplyLeftDockGeometry()
        {
            if (_windowRect == null) return;
            Vector2 parentSize = GetParentSize();
            float maxW = Mathf.Min(_maxSize.x, Mathf.Max(320f, parentSize.x * 0.45f));
            _currentDockedWidth = Mathf.Clamp(CurrentDockedWidth, _minSize.x, maxW);

            _windowRect.anchorMin = new Vector2(0f, 0f);
            _windowRect.anchorMax = new Vector2(0f, _topAnchorY);
            _windowRect.pivot = new Vector2(0f, 0.5f);
            _windowRect.offsetMin = Vector2.zero;
            _windowRect.offsetMax = new Vector2(_currentDockedWidth, 0f);
        }

        public void CenterInsideParent()
        {
            if (_dockLeftFullHeight)
            {
                ApplyLeftDockGeometry();
                return;
            }
            if (_windowRect == null || !(_windowRect.parent is RectTransform prt)) return;
            Rect pRect = prt.rect;
            Vector2 size = _windowRect.sizeDelta;
            float safeHeight = Mathf.Max(size.y, pRect.height - TopBarReservePx);

            float cx = (pRect.width - size.x) * 0.5f;
            float cy = -(TopBarReservePx + (safeHeight - size.y) * 0.5f);
            _windowRect.anchoredPosition = new Vector2(cx, cy);
            ClampInsideParent();
        }

        public void ToggleOpen()
        {
            SetOpen(!IsOpen);
        }

        public void BringToFront()
        {
            if (_windowRect == null || _windowRect.parent == null) return;
            _windowRect.SetAsLastSibling();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            BringToFront();
        }

        public void ApplyDragDelta(Vector2 screenDelta)
        {
            if (_dockLeftFullHeight || _windowRect == null) return;
            Canvas c = ResolveCanvas();
            float scale = c != null && c.scaleFactor > 0.01f ? c.scaleFactor : 1f;
            _windowRect.anchoredPosition += screenDelta / scale;
            _hasUserMoved = true;
            ClampInsideParent();
        }

        public void ApplyResizeDelta(Vector2 screenDelta)
        {
            if (_windowRect == null) return;
            Canvas c = ResolveCanvas();
            float scale = c != null && c.scaleFactor > 0.01f ? c.scaleFactor : 1f;
            Vector2 delta = screenDelta / scale;

            if (_dockLeftFullHeight)
            {
                SetDockedWidth(CurrentDockedWidth + delta.x);
                return;
            }

            Vector2 parentSize = GetParentSize();
            float maxW = Mathf.Min(_maxSize.x, Mathf.Max(_minSize.x, parentSize.x - 16f));
            float maxH = Mathf.Min(_maxSize.y, Mathf.Max(_minSize.y, parentSize.y - TopBarReservePx - 12f));

            float newW = Mathf.Clamp(_windowRect.sizeDelta.x + delta.x, _minSize.x, maxW);
            float newH = Mathf.Clamp(_windowRect.sizeDelta.y - delta.y, _minSize.y, maxH);
            _windowRect.sizeDelta = new Vector2(newW, newH);
            _hasUserMoved = true;
            ClampInsideParent();
        }

        private Vector2 GetParentSize()
        {
            if (_windowRect != null && _windowRect.parent is RectTransform prt)
            {
                Vector2 sz = prt.rect.size;
                if (sz.x > 10f && sz.y > 10f) return sz;
            }
            return new Vector2(640f, 640f);
        }

        public void ClampInsideParent()
        {
            if (_dockLeftFullHeight)
            {
                ApplyLeftDockGeometry();
                return;
            }
            if (_windowRect == null || !(_windowRect.parent is RectTransform prt)) return;
            Rect pRect = prt.rect;
            Vector2 size = _windowRect.sizeDelta;

            float minX = 4f;
            float maxX = Mathf.Max(minX, pRect.width - size.x - 4f);
            float maxY = -TopBarReservePx;
            float minY = Mathf.Min(maxY, -(pRect.height - size.y - 4f));

            Vector2 pos = _windowRect.anchoredPosition;
            pos.x = Mathf.Clamp(pos.x, minX, maxX);
            pos.y = Mathf.Clamp(pos.y, minY, maxY);
            _windowRect.anchoredPosition = pos;
        }
    }
}
