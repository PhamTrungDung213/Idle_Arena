using AIArena.Core;
using AIArena.Data;
using AIArena.Visuals;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Splits the viewport into a dedicated Left Chat Zone (when Chat is open) and a dedicated,
    /// zero-overlap Right Arena Zone (4 Corner HUDs, Phase Stages, Modals, and centered 2.5D Camera).
    /// Automatically scales Canvas reference resolution and Camera ortho zoom on square/narrow screens
    /// so the Right Arena ALWAYS retains >= 640 logical units of width and zero UI or room clipping.
    /// </summary>
    public sealed class ResponsiveLayoutController : MonoBehaviour
    {
        private const float BaseArenaWidth = 640f;
        private const float BaseCanvasHeight = 640f;
        private const float RoomFitHalfWidthWorld = 9.6f;

        [SerializeField] private RectTransform _arenaRegion;
        [SerializeField] private RectTransform _modalLayer;
        [SerializeField] private FloatingWindowController _leftChatDock;
        [SerializeField] private CanvasScaler _canvasScaler;

        private WindowLayoutMode _activeMode = WindowLayoutMode.CornerBox;
        private bool _chatOpen;
        private float _chatWidth;
        private int _lastScreenW;
        private int _lastScreenH;

        public WindowLayoutMode ActiveMode => _activeMode;
        public bool IsSideBySideSplitActive { get; private set; }
        public float ActiveLeftChatWidth => IsSideBySideSplitActive ? _chatWidth : 0f;

        public void SetReferences(
            RectTransform arenaRegion,
            RectTransform modalLayer = null,
            FloatingWindowController leftChatDock = null,
            CanvasScaler canvasScaler = null)
        {
            _arenaRegion = arenaRegion;
            _modalLayer = modalLayer;
            _leftChatDock = leftChatDock;
            _canvasScaler = canvasScaler != null ? canvasScaler : GetComponent<CanvasScaler>();
            ApplyLayout(_activeMode);
        }

        private void OnEnable()
        {
            EventBus.Instance.Subscribe<WindowLayoutChangedEvent>(OnWindowLayoutChanged);
            if (_leftChatDock != null)
            {
                _leftChatDock.OnDockStateChanged += OnLeftChatDockChanged;
                _chatOpen = _leftChatDock.IsOpen;
                _chatWidth = _chatOpen ? _leftChatDock.CurrentDockedWidth : 0f;
                if (_chatOpen && WindowManager.HasInstance)
                {
                    WindowManager.Instance.SetLeftChatWing(true, _chatWidth);
                }
            }
            ApplyLayout(_activeMode);
        }

        private void OnDisable()
        {
            EventBus.Instance.Unsubscribe<WindowLayoutChangedEvent>(OnWindowLayoutChanged);
            if (_leftChatDock != null)
            {
                _leftChatDock.OnDockStateChanged -= OnLeftChatDockChanged;
            }
        }

        private void Update()
        {
            if (Screen.width != _lastScreenW || Screen.height != _lastScreenH)
            {
                _lastScreenW = Screen.width;
                _lastScreenH = Screen.height;
                ApplyLayout(_activeMode);
            }
        }

        private void OnLeftChatDockChanged(bool open, float width)
        {
            bool openChanged = _chatOpen != open;
            _chatOpen = open;
            _chatWidth = open ? width : 0f;

            // In standalone builds, automatically expand/shrink the OS window on the left when Chat opens/closes!
            if (openChanged && WindowManager.HasInstance)
            {
                WindowManager.Instance.SetLeftChatWing(open, _leftChatDock != null ? _leftChatDock.CurrentDockedWidth : 224f);
            }

            ApplyLayout(_activeMode);
        }

        public void ApplyLayout(WindowLayoutMode mode)
        {
            // TaskbarStrip mode has been removed; always run clean dedicated Left-Chat + Right-Arena split.
            _activeMode = WindowLayoutMode.CornerBox;
            if (_arenaRegion == null) return;

            const float topAnchorY = 0.942f;
            float aspect = Screen.height > 0 ? Mathf.Max(0.45f, (float)Screen.width / Screen.height) : 1f;

            // Always sync live dock state from _leftChatDock so ApplyLayout never goes stale before/after OnEnable!
            if (_leftChatDock != null)
            {
                _chatOpen = _leftChatDock.IsOpen;
                _chatWidth = _chatOpen ? _leftChatDock.CurrentDockedWidth : 0f;
            }

            // Dedicated side-by-side split ALWAYS activates whenever Chat is open (zero Arena overlap at any resolution!).
            bool sideBySide = _chatOpen && _chatWidth > 1f;
            IsSideBySideSplitActive = sideBySide;

            // Ensure Canvas width ALWAYS fits LeftChatWidth + 640 logical Arena units without squishing Corner HUDs or Stages!
            float requiredWidth = sideBySide ? (_chatWidth + BaseArenaWidth) : BaseArenaWidth;
            float refHeight = Mathf.Max(BaseCanvasHeight, requiredWidth / aspect);
            if (_canvasScaler != null)
            {
                _canvasScaler.referenceResolution = new Vector2(refHeight, refHeight);
                _canvasScaler.matchWidthOrHeight = 1.0f;
            }

            float canvasWidth = refHeight * aspect;
            float leftOffset = 0f;
            if (sideBySide)
            {
                float maxAllowedChat = Mathf.Max(172f, canvasWidth - BaseArenaWidth);
                leftOffset = Mathf.Clamp(_chatWidth, 172f, Mathf.Min(380f, maxAllowedChat));
                _chatWidth = leftOffset;
            }

            if (_leftChatDock != null)
            {
                _leftChatDock.SetTopAnchor(topAnchorY);
                if (sideBySide) _leftChatDock.SyncVisualWidthWithoutNotify(leftOffset);
            }

            _arenaRegion.anchorMin = new Vector2(0f, 0f);
            _arenaRegion.anchorMax = new Vector2(1f, 0.94f);
            _arenaRegion.offsetMin = new Vector2(leftOffset, 0f);
            _arenaRegion.offsetMax = Vector2.zero;

            if (_modalLayer != null)
            {
                _modalLayer.anchorMin = new Vector2(0f, 0f);
                _modalLayer.anchorMax = new Vector2(1f, topAnchorY);
                _modalLayer.offsetMin = new Vector2(leftOffset, 0f);
                _modalLayer.offsetMax = Vector2.zero;
            }

            SetCornerCardScale(1.0f);

            // Frame the 2.5D Isometric Dungeon Room dead-center inside the Right Arena Zone [chatFrac .. 1.0]
            // with full left/right wall margins and zero bleed behind the Left Chat column!
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                float chatFrac = sideBySide && canvasWidth > 1f ? Mathf.Clamp01(leftOffset / canvasWidth) : 0f;
                float arenaWidthFrac = Mathf.Max(0.45f, 1f - chatFrac);
                float desiredOrtho = Mathf.Max(10.0f, RoomFitHalfWidthWorld / (aspect * arenaWidthFrac));

                var pp = mainCam.GetComponent<PixelPerfectCamera>();
                bool usePixelPerfect = pp != null
                    && !sideBySide
                    && Mathf.Abs(aspect - 1f) < 0.02f
                    && Screen.width >= 320
                    && Screen.width % 320 == 0;

                if (pp != null)
                {
                    pp.enabled = usePixelPerfect;
                }

                float worldHeight;
                float worldWidth;
                if (usePixelPerfect && pp.assetsPPU > 0 && pp.refResolutionX > 0 && pp.refResolutionY > 0 && Screen.height > 0)
                {
                    int pixelRatio = Mathf.Max(1, Mathf.Min(Screen.width / pp.refResolutionX, Screen.height / pp.refResolutionY));
                    worldWidth = (float)Screen.width / (pp.assetsPPU * pixelRatio);
                    worldHeight = (float)Screen.height / (pp.assetsPPU * pixelRatio);
                }
                else
                {
                    mainCam.orthographicSize = desiredOrtho;
                    worldHeight = desiredOrtho * 2f;
                    worldWidth = worldHeight * aspect;
                }

                float worldOffsetX = sideBySide ? -(worldWidth * chatFrac * 0.5f) : 0f;

                // Center vertically inside open arena between Top HUD/Pill and Bottom CombatTurnStrip
                float topBarFrac = 1f - topAnchorY;
                const float bottomStripFrac = 0.084f;
                float worldOffsetY = -worldHeight * ((bottomStripFrac - topBarFrac) * 0.5f);

                var shaker = mainCam.GetComponent<ArenaCameraShake>();
                if (shaker != null) shaker.SetBaseOffset(worldOffsetX, worldOffsetY);
                else mainCam.transform.localPosition = new Vector3(worldOffsetX, worldOffsetY, -10f);
            }
        }

        private void SetCornerCardScale(float scale)
        {
            if (_arenaRegion == null) return;
            Vector3 s = new Vector3(scale, scale, 1f);
            for (int i = 0; i < _arenaRegion.childCount; i++)
            {
                Transform child = _arenaRegion.GetChild(i);
                if (child.name.StartsWith("CornerHUD_"))
                {
                    child.localScale = s;
                }
            }
        }

        private void OnWindowLayoutChanged(WindowLayoutChangedEvent e)
        {
            ApplyLayout(e.LayoutMode);
        }
    }
}
