using System.Collections.Generic;
using AIArena.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Allows clicking and dragging ANYWHERE in the game scene (except interactive UI controls like
    /// Buttons, Toggles, Sliders, Dropdowns, ScrollRects, or Floating Chat drag/resize handles)
    /// to smoothly drag the game's OS window on Windows. Respects WindowManager.AllowWindowDrag lock!
    /// Zero GC allocations on click.
    /// </summary>
    public sealed class SceneWindowDragger : MonoBehaviour
    {
        private readonly List<RaycastResult> _raycastBuffer = new(16);
        private PointerEventData _pointerData;

        private void Update()
        {
            if (!WindowManager.HasInstance || !WindowManager.Instance.AllowWindowDrag) return;
            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

            Vector2 screenPos = mouse.position.ReadValue();
            if (IsPointerOverInteractiveControl(screenPos)) return;

            WindowManager.Instance.BeginNativeWindowDrag();
        }

        public bool IsPointerOverInteractiveControl(Vector2 screenPos)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;

            if (_pointerData == null) _pointerData = new PointerEventData(es);
            _pointerData.position = screenPos;

            _raycastBuffer.Clear();
            es.RaycastAll(_pointerData, _raycastBuffer);

            for (int i = 0; i < _raycastBuffer.Count; i++)
            {
                GameObject hitGo = _raycastBuffer[i].gameObject;
                if (IsInteractiveObject(hitGo))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsInteractiveObject(GameObject go)
        {
            if (go == null) return false;
            if (go.GetComponentInParent<Selectable>() != null) return true;
            if (go.GetComponentInParent<ScrollRect>() != null) return true;
            if (go.GetComponentInParent<FloatingWindowDragHandle>() != null) return true;
            if (go.GetComponentInParent<FloatingWindowResizeHandle>() != null) return true;
            if (go.GetComponentInParent<FloatingWindowController>() != null) return true;
            return false;
        }
    }
}
