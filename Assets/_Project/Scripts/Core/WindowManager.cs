using System;
using System.Collections;
using System.Runtime.InteropServices;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Core
{
    /// <summary>
    /// Manages Square/Corner window sizing, DPI-accurate framing, anchoring, Always-on-Top pinning (HWND_TOPMOST),
    /// Borderless styling, click-anywhere non-blocking OS drag, and Lock/Unlock movement.
    /// Synchronizes Win32 style changes AFTER Unity's async Screen.SetResolution completes so the window
    /// never flickers or distorts its 1:1 square client viewport.
    /// </summary>
    public sealed class WindowManager : MonoSingleton<WindowManager>
    {
        [SerializeField] private WindowPresetsConfig _presetsConfig;

        public WindowPresetsConfig PresetsConfig => _presetsConfig;
        public WindowLayoutMode CurrentLayoutMode { get; private set; } = WindowLayoutMode.CornerBox;
        public WindowAnchorMode CurrentAnchor { get; private set; } = WindowAnchorMode.CenterFree;
        public bool AlwaysOnTop { get; private set; }
        public bool Borderless { get; private set; }
        public bool AllowWindowDrag { get; private set; } = true;
        public bool HasCustomWindowPos { get; private set; }
        public int SavedWindowPosX { get; private set; }
        public int SavedWindowPosY { get; private set; }
        public int CurrentWidth { get; private set; } = 720;
        public int CurrentHeight { get; private set; } = 720;
        public int ActiveLeftChatWingPx { get; private set; }
        public int EffectiveWindowWidth => CurrentWidth + ActiveLeftChatWingPx;

        private bool _hasAppliedNativeOnce;
#if !UNITY_EDITOR
        private Coroutine _deferredStyleRoutine;
#endif
        private bool _isDraggingWindow;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private IntPtr _cachedHwnd = IntPtr.Zero;
        private IntPtr _dragHwnd = IntPtr.Zero;
        private POINT _dragStartCursor;
        private int _dragStartWinX;
        private int _dragStartWinY;
        private int _lastAppliedDragX;
        private int _lastAppliedDragY;
#endif

        public bool IsDraggingWindow => _isDraggingWindow;
        public bool IsWindowMaximized
        {
            get
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                IntPtr hwnd = ResolveMainWindowHandle();
                return hwnd != IntPtr.Zero && IsZoomed(hwnd);
#else
                return false;
#endif
            }
        }
#pragma warning disable CS0067
        public event Action<int, int> OnWindowDraggedToPosition;
#pragma warning restore CS0067

        public void SetConfig(WindowPresetsConfig config)
        {
            _presetsConfig = config;
        }

        public void SetAllowWindowDrag(bool allow)
        {
            AllowWindowDrag = allow;
            if (!allow) _isDraggingWindow = false;
        }

        public void SetCustomWindowPosition(bool hasCustom, int x, int y)
        {
            HasCustomWindowPos = hasCustom;
            SavedWindowPosX = x;
            SavedWindowPosY = y;
        }

        public void ApplyPreset(int index)
        {
            if (_presetsConfig == null || index < 0 || index >= _presetsConfig.Presets.Count) return;
            WindowPreset preset = _presetsConfig.Presets[index];
            HasCustomWindowPos = false;
            ApplyWindowSettings(preset.Width, preset.Height, preset.LayoutMode, preset.DefaultAnchor, AlwaysOnTop, Borderless, AllowWindowDrag);
        }

        /// <summary>
        /// Clamps requested client dimensions into the monitor's usable work area while strictly preserving
        /// a 1:1 square aspect ratio whenever width == height (so oversized square presets never squash vertically).
        /// </summary>
        public static void FitWindowSizeToWorkArea(
            int requestedW,
            int requestedH,
            int maxClientW,
            int maxClientH,
            out int fittedW,
            out int fittedH)
        {
            int safeMaxW = Mathf.Max(360, maxClientW);
            int safeMaxH = Mathf.Max(360, maxClientH);
            if (requestedW == requestedH)
            {
                int side = Mathf.Clamp(Mathf.Min(requestedW, Mathf.Min(safeMaxW, safeMaxH)), 360, 2160);
                fittedW = side;
                fittedH = side;
                return;
            }

            fittedW = Mathf.Clamp(requestedW, 360, Mathf.Min(2560, safeMaxW));
            fittedH = Mathf.Clamp(requestedH, 360, Mathf.Min(2160, safeMaxH));
        }

        public void ApplyWindowSettings(
            int width,
            int height,
            WindowLayoutMode layoutMode,
            WindowAnchorMode anchor,
            bool alwaysOnTop,
            bool borderless,
            bool allowWindowDrag = true,
            bool useSavedPosition = false,
            int savedX = 0,
            int savedY = 0)
        {
            // TaskbarStrip has been removed; always run clean CornerBox/Square layout.
            layoutMode = WindowLayoutMode.CornerBox;

            int nextW = Mathf.Clamp(width, 360, 2560);
            int nextH = Mathf.Clamp(height, 360, 2160);

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (TryGetWorkAreaAndFrameOverhead(borderless, out RECT workArea, out int frameW, out int frameH))
            {
                int maxClientW = (workArea.Right - workArea.Left) - frameW;
                int maxClientH = (workArea.Bottom - workArea.Top) - frameH;
                FitWindowSizeToWorkArea(nextW, nextH, maxClientW, maxClientH, out nextW, out nextH);
                if (ActiveLeftChatWingPx > 0)
                {
                    int availWing = maxClientW - nextW - 16;
                    ActiveLeftChatWingPx = availWing >= 180 ? Mathf.Min(ActiveLeftChatWingPx, availWing) : 0;
                }
            }
#endif

            bool sizeChanged = !_hasAppliedNativeOnce || nextW != CurrentWidth || nextH != CurrentHeight;
            bool styleOrPosChanged = !_hasAppliedNativeOnce
                                     || layoutMode != CurrentLayoutMode
                                     || anchor != CurrentAnchor
                                     || alwaysOnTop != AlwaysOnTop
                                     || borderless != Borderless
                                     || useSavedPosition != HasCustomWindowPos
                                     || (useSavedPosition && (savedX != SavedWindowPosX || savedY != SavedWindowPosY));

            CurrentWidth = nextW;
            CurrentHeight = nextH;
            CurrentLayoutMode = layoutMode;
            CurrentAnchor = anchor;
            AlwaysOnTop = alwaysOnTop;
            Borderless = borderless;
            AllowWindowDrag = allowWindowDrag;

            if (useSavedPosition)
            {
                HasCustomWindowPos = true;
                SavedWindowPosX = savedX;
                SavedWindowPosY = savedY;
            }
            else
            {
                HasCustomWindowPos = false;
            }

            if (sizeChanged || styleOrPosChanged)
            {
                _hasAppliedNativeOnce = true;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                // If user picked a specific window size preset while maximized, cleanly restore from maximized first
                if (sizeChanged && IsWindowMaximized)
                {
                    IntPtr hwnd = ResolveMainWindowHandle();
                    if (hwnd != IntPtr.Zero) ShowWindow(hwnd, SW_RESTORE);
                }
#endif
                ApplyResolutionAndDeferredStyle(forceResolution: sizeChanged);
            }

            EventBus.Instance.Publish(new WindowLayoutChangedEvent
            {
                LayoutMode = CurrentLayoutMode,
                Width = EffectiveWindowWidth,
                Height = CurrentHeight
            });
        }

        /// <summary>
        /// In Standalone Windows builds, expands the window cleanly to the left when the Left Chat Dock opens
        /// (keeping the square Arena stationary and unobstructed), and shrinks back when closed.
        /// </summary>
        public void SetLeftChatWing(bool open, float canvasChatWidth)
        {
            // When the window is maximized, keep its OS size intact so the Left Chat Dock splits cleanly inside!
            if (IsWindowMaximized) return;

            int targetWing = (open && CurrentWidth <= 1440)
                ? Mathf.Clamp(Mathf.RoundToInt(canvasChatWidth * (CurrentHeight / 640f)), 180, 520)
                : 0;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (targetWing > 0 && TryGetWorkAreaAndFrameOverhead(Borderless, out RECT workArea, out int frameW, out _))
            {
                int availableWing = (workArea.Right - workArea.Left) - CurrentWidth - frameW - 16;
                targetWing = availableWing >= 180 ? Mathf.Min(targetWing, availableWing) : 0;
            }
#endif

            if (targetWing == ActiveLeftChatWingPx) return;
            int deltaWing = targetWing - ActiveLeftChatWingPx;
            ActiveLeftChatWingPx = targetWing;

#if !UNITY_EDITOR
            if (HasCustomWindowPos)
            {
                SavedWindowPosX -= deltaWing;
            }
            ApplyResolutionAndDeferredStyle(forceResolution: true);
#else
            _ = deltaWing;
#endif
        }

        private void ApplyResolutionAndDeferredStyle(bool forceResolution)
        {
#if !UNITY_EDITOR
            int targetW = EffectiveWindowWidth;
            int targetH = CurrentHeight;
            bool needResChange = forceResolution || Screen.width != targetW || Screen.height != targetH || Screen.fullScreenMode != FullScreenMode.Windowed;

            if (needResChange)
            {
                Screen.SetResolution(targetW, targetH, FullScreenMode.Windowed);
                // Unity applies Screen.SetResolution asynchronously at end of frame and resets Win32 GWL_STYLE!
                // Re-apply native Borderless/Topmost/Pos 2 frames AFTER SetResolution so it never jumps back to bordered.
                if (_deferredStyleRoutine != null) StopCoroutine(_deferredStyleRoutine);
                _deferredStyleRoutine = StartCoroutine(ApplyNativeStyleAfterResolutionFrames());
            }
            else
            {
                ApplyNativeWindowStyleAndPosition();
            }
#else
            _ = forceResolution;
#endif
        }

#if !UNITY_EDITOR
        private IEnumerator ApplyNativeStyleAfterResolutionFrames()
        {
            yield return null;
            yield return null;
            ApplyNativeWindowStyleAndPosition();
            _deferredStyleRoutine = null;
        }
#endif

        /// <summary>
        /// Initiates non-blocking per-frame Windows cursor-tracked dragging from anywhere inside the game scene.
        /// Unlike blocking Win32 WM_NCLBUTTONDOWN (which freezes Unity's main loop during drag),
        /// this keeps the entire arena, combat, animations, timers, and AI chat running smoothly at full FPS!
        /// </summary>
        public bool BeginNativeWindowDrag()
        {
            if (!AllowWindowDrag || IsWindowMaximized) return false;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try
            {
                IntPtr hwnd = ResolveMainWindowHandle();
                if (hwnd == IntPtr.Zero) return false;
                if (!GetCursorPos(out POINT cursor) || !GetWindowRect(hwnd, out RECT rect)) return false;

                _dragHwnd = hwnd;
                _dragStartCursor = cursor;
                _dragStartWinX = rect.Left;
                _dragStartWinY = rect.Top;
                _lastAppliedDragX = rect.Left;
                _lastAppliedDragY = rect.Top;
                _isDraggingWindow = true;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WindowManager] Smooth window drag start skipped: {ex.Message}");
                return false;
            }
#else
            return true;
#endif
        }

        private void Update()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (!_isDraggingWindow) return;

            bool leftHeld = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
            if (!leftHeld || !AllowWindowDrag || _dragHwnd == IntPtr.Zero)
            {
                _isDraggingWindow = false;
                if (_dragHwnd != IntPtr.Zero && GetWindowRect(_dragHwnd, out RECT endRect))
                {
                    HasCustomWindowPos = true;
                    SavedWindowPosX = endRect.Left;
                    SavedWindowPosY = endRect.Top;
                    OnWindowDraggedToPosition?.Invoke(SavedWindowPosX, SavedWindowPosY);
                }
                _dragHwnd = IntPtr.Zero;
                return;
            }

            if (GetCursorPos(out POINT cur))
            {
                int newX = _dragStartWinX + (cur.X - _dragStartCursor.X);
                int newY = _dragStartWinY + (cur.Y - _dragStartCursor.Y);
                if (newX != _lastAppliedDragX || newY != _lastAppliedDragY)
                {
                    _lastAppliedDragX = newX;
                    _lastAppliedDragY = newY;
                    SetWindowPos(_dragHwnd, IntPtr.Zero, newX, newY, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                }
            }
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private IntPtr ResolveMainWindowHandle()
        {
            IntPtr active = GetActiveWindow();
            if (active != IntPtr.Zero)
            {
                _cachedHwnd = active;
            }
            return _cachedHwnd;
        }

        private static int BuildWindowStyle(int currentStyle, bool borderless)
        {
            if (borderless)
            {
                currentStyle &= ~(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU | WS_BORDER | WS_DLGFRAME);
                currentStyle |= unchecked((int)WS_POPUP);
            }
            else
            {
                currentStyle &= ~unchecked((int)WS_POPUP);
                currentStyle |= (WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU);
            }
            return currentStyle;
        }

        private void GetWindowFrameOverhead(IntPtr hwnd, int style, bool borderless, out int extraW, out int extraH)
        {
            extraW = 0;
            extraH = 0;
            if (borderless) return;

            RECT r = new RECT { Left = 0, Top = 0, Right = 640, Bottom = 640 };
            uint exStyle = hwnd != IntPtr.Zero ? unchecked((uint)GetWindowLong(hwnd, GWL_EXSTYLE)) : 0u;
            bool adjusted = false;
            try
            {
                uint dpi = hwnd != IntPtr.Zero ? GetDpiForWindow(hwnd) : 96u;
                if (dpi == 0u) dpi = 96u;
                adjusted = AdjustWindowRectExForDpi(ref r, unchecked((uint)style), false, exStyle, dpi);
            }
            catch (EntryPointNotFoundException)
            {
                adjusted = false;
            }

            if (!adjusted)
            {
                r = new RECT { Left = 0, Top = 0, Right = 640, Bottom = 640 };
                AdjustWindowRect(ref r, unchecked((uint)style), false);
            }

            extraW = Mathf.Max(0, (r.Right - r.Left) - 640);
            extraH = Mathf.Max(0, (r.Bottom - r.Top) - 640);
        }

        private bool TryGetWorkAreaAndFrameOverhead(bool borderless, out RECT workArea, out int extraW, out int extraH)
        {
            workArea = default;
            extraW = 0;
            extraH = 0;
            try
            {
                if (!SystemParametersInfo(SPI_GETWORKAREA, 0, ref workArea, 0)) return false;
                if (workArea.Right - workArea.Left < 360 || workArea.Bottom - workArea.Top < 360) return false;
                IntPtr hwnd = ResolveMainWindowHandle();
                int baseStyle = hwnd != IntPtr.Zero ? GetWindowLong(hwnd, GWL_STYLE) : 0;
                int targetStyle = BuildWindowStyle(baseStyle, borderless);
                GetWindowFrameOverhead(hwnd, targetStyle, borderless, out extraW, out extraH);
                return true;
            }
            catch
            {
                return false;
            }
        }
#endif

        private void ApplyNativeWindowStyleAndPosition()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try
            {
                IntPtr hwnd = ResolveMainWindowHandle();
                if (hwnd == IntPtr.Zero) return;

                bool wasMaximized = IsZoomed(hwnd);
                int style = BuildWindowStyle(GetWindowLong(hwnd, GWL_STYLE), Borderless);
                SetWindowLong(hwnd, GWL_STYLE, style);

                IntPtr zOrder = AlwaysOnTop ? HWND_TOPMOST : HWND_NOTOPMOST;
                if (wasMaximized && !Borderless)
                {
                    // Preserve maximized window geometry cleanly; only update z-order & frame!
                    SetWindowPos(hwnd, zOrder, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
                    return;
                }

                RECT workArea = default;
                SystemParametersInfo(SPI_GETWORKAREA, 0, ref workArea, 0);
                int areaW = workArea.Right - workArea.Left;
                int areaH = workArea.Bottom - workArea.Top;

                GetWindowFrameOverhead(hwnd, style, Borderless, out int frameExtraW, out int frameExtraH);

                // Size outer OS frame by adding exact DPI frame chrome so the inner client viewport stays true 1:1!
                int outerW = wasMaximized ? areaW : EffectiveWindowWidth + frameExtraW;
                int outerH = wasMaximized ? areaH : CurrentHeight + frameExtraH;
                int x = wasMaximized ? workArea.Left : workArea.Left + (areaW - outerW) / 2;
                int y = wasMaximized ? workArea.Top : workArea.Top + (areaH - outerH) / 2;

                if (!wasMaximized && HasCustomWindowPos)
                {
                    x = Mathf.Clamp(SavedWindowPosX, workArea.Left - outerW + 80, workArea.Right - 80);
                    y = Mathf.Clamp(SavedWindowPosY, workArea.Top, workArea.Bottom - 60);
                }
                else if (!wasMaximized)
                {
                    switch (CurrentAnchor)
                    {
                        case WindowAnchorMode.BottomTaskbar:
                            x = workArea.Left + (areaW - outerW) / 2;
                            y = workArea.Bottom - outerH;
                            break;
                        case WindowAnchorMode.BottomRight:
                            x = workArea.Right - outerW - 8;
                            y = workArea.Bottom - outerH - 8;
                            break;
                        case WindowAnchorMode.BottomLeft:
                            x = workArea.Left + 8;
                            y = workArea.Bottom - outerH - 8;
                            break;
                        case WindowAnchorMode.TopRight:
                            x = workArea.Right - outerW - 8;
                            y = workArea.Top + 8;
                            break;
                    }

                    // Keep the titlebar & window cleanly inside the desktop work area even on large presets
                    x = Mathf.Clamp(x, workArea.Left, Mathf.Max(workArea.Left, workArea.Right - outerW));
                    y = Mathf.Clamp(y, workArea.Top, Mathf.Max(workArea.Top, workArea.Bottom - outerH));
                }

                SetWindowPos(hwnd, zOrder, x, y, outerW, outerH, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WindowManager] Win32 window styling skipped: {ex.Message}");
            }
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const uint WS_POPUP = 0x80000000;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_BORDER = 0x00800000;
        private const int WS_DLGFRAME = 0x00400000;
        private const int WS_SYSMENU = 0x00080000;
        private const int WS_MINIMIZEBOX = 0x00020000;
        private const int WS_MAXIMIZEBOX = 0x00010000;
        private const uint SPI_GETWORKAREA = 0x0030;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int SW_RESTORE = 9;
        private const int VK_LBUTTON = 0x01;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool AdjustWindowRect(ref RECT lpRect, uint dwStyle, bool bMenu);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool AdjustWindowRectExForDpi(ref RECT lpRect, uint dwStyle, bool bMenu, uint dwExStyle, uint dpi);
#endif
    }
}
