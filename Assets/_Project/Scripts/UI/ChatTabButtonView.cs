using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    public sealed class ChatTabButtonView : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private Image _background;
        [SerializeField] private TMP_Text _label;

        private string _channelId;
        private string _title;
        private Action<string> _onSelect;

        public string ChannelId => _channelId;

        public void Wire(Button btn, Image bg, TMP_Text lbl)
        {
            _button = btn;
            _background = bg;
            _label = lbl;
        }

        public void Bind(string channelId, string title, Action<string> onSelect)
        {
            _channelId = channelId;
            _title = title;
            _onSelect = onSelect;

            if (_button != null)
            {
                _button.onClick.RemoveAllListeners();
                _button.onClick.AddListener(() => _onSelect?.Invoke(_channelId));
            }
            SetState(false, 0);
        }

        public void SetState(bool selected, int unreadCount)
        {
            if (_background != null)
            {
                _background.color = selected
                    ? new Color(1.00f, 0.90f, 0.58f, 1f)
                    : new Color(0.70f, 0.65f, 0.78f, 0.95f);
            }

            if (_label != null)
            {
                _label.color = selected
                    ? new Color(1.00f, 0.95f, 0.80f, 1f)
                    : new Color(0.82f, 0.77f, 0.68f, 1f);
                _label.text = (!selected && unreadCount > 0)
                    ? $"{_title} <color=#F7D774>({unreadCount})</color>"
                    : _title;

                var le = GetComponent<LayoutElement>();
                if (le != null)
                {
                    float pref = Mathf.Clamp(_label.GetPreferredValues(_label.text).x + 12f, 42f, 112f);
                    le.preferredWidth = pref;
                    if (transform is RectTransform rt) rt.sizeDelta = new Vector2(pref, rt.sizeDelta.y);
                    if (transform.parent is RectTransform prt) LayoutRebuilder.MarkLayoutForRebuild(prt);
                }
            }
        }
    }
}
