using UnityEngine;
using UnityEngine.EventSystems;

namespace AIArena.UI
{
    public sealed class FloatingWindowResizeHandle : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler
    {
        [SerializeField] private FloatingWindowController _controller;

        public void Wire(FloatingWindowController ctrl) => _controller = ctrl;

        public void OnPointerDown(PointerEventData eventData) => _controller?.BringToFront();
        public void OnBeginDrag(PointerEventData eventData) => _controller?.BringToFront();
        public void OnDrag(PointerEventData eventData) => _controller?.ApplyResizeDelta(eventData.delta);
    }
}
