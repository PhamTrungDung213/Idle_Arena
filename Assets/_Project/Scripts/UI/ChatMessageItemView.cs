using AIArena.Chat;
using AIArena.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Renders one message row inside ChatWindowView with distinct visual treatments for
    /// Spoken Dialogue, Private Inner Thoughts ('Nội tâm' — soft lavender italic), and subtle Diegetic Narrator lines.
    /// </summary>
    public sealed class ChatMessageItemView : MonoBehaviour
    {
        [SerializeField] private Image _rowBackground;
        [SerializeField] private TMP_Text _bodyText;
        [SerializeField] private GameObject _tradeCardRoot;
        [SerializeField] private TMP_Text _tradeCardText;
        [SerializeField] private Button _peekButton;

        private ChatMessage _boundMessage;
        private bool _peekingOriginal;

        private static readonly Color DefaultRowBg = new Color(0.095f, 0.080f, 0.145f, 0.64f);
        private static readonly Color ThoughtRowBg = new Color(0.130f, 0.090f, 0.195f, 0.78f);
        private static readonly Color NarratorRowBg = new Color(0.125f, 0.100f, 0.060f, 0.42f);

        public string MessageId => _boundMessage != null ? _boundMessage.MessageId : null;

        public void Wire(TMP_Text body, GameObject tradeRoot, TMP_Text tradeTxt, Button peekBtn, Image rowBg = null)
        {
            _bodyText = body;
            _tradeCardRoot = tradeRoot;
            _tradeCardText = tradeTxt;
            _peekButton = peekBtn;
            _rowBackground = rowBg != null ? rowBg : GetComponent<Image>();
        }

        private void Awake()
        {
            if (_rowBackground == null) _rowBackground = GetComponent<Image>();
            if (_peekButton != null) _peekButton.onClick.AddListener(TogglePeek);
        }

        public void Bind(ChatMessage msg)
        {
            _boundMessage = msg;
            _peekingOriginal = false;
            RefreshVisual();
        }

        public void RefreshVisual()
        {
            if (_boundMessage == null || _bodyText == null) return;

            bool spectatorAllowed = ChatManager.HasInstance && ChatManager.Instance.SpectatorRevealRecalled;

            if (_boundMessage.Status == ChatMessageStatus.Deleted && !spectatorAllowed)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            string hex = ColorUtility.ToHtmlStringRGB(_boundMessage.SenderColor);

            // 1. Subtle diegetic narrator milestone (no "HỆ THỐNG:" label!)
            if (_boundMessage.SenderAiId < 0)
            {
                if (_rowBackground != null) _rowBackground.color = NarratorRowBg;
                _bodyText.alignment = TextAlignmentOptions.Center;
                _bodyText.text = $"<i><color=#EBCC82>{_boundMessage.Text}</color></i>";
                if (_tradeCardRoot != null) _tradeCardRoot.SetActive(false);
                return;
            }

            _bodyText.alignment = TextAlignmentOptions.Left;

            // 2. Private Inner Thought ('Nội tâm' — hidden from other AIs, styled in soft italic lavender)
            if (_boundMessage.ChannelType == ChatChannelType.InnerThought)
            {
                if (_rowBackground != null) _rowBackground.color = ThoughtRowBg;
                _bodyText.text = $"<color=#9B8FB8>[{_boundMessage.Timestamp}]</color> <color=#{hex}>{_boundMessage.SenderName}</color> <color=#9B8FB8><i>nghĩ:</i></color> <i><color=#D6C9F0>{_boundMessage.Text}</color></i>";
                if (_tradeCardRoot != null) _tradeCardRoot.SetActive(false);
                return;
            }

            // 3. Spoken Public / Private Dialogue
            if (_rowBackground != null) _rowBackground.color = DefaultRowBg;

            if (_boundMessage.Status == ChatMessageStatus.Active)
            {
                _bodyText.text = $"<color=#9E9078>[{_boundMessage.Timestamp}]</color> <color=#{hex}><b>{_boundMessage.SenderName}:</b></color> <color=#F6ECD8>{_boundMessage.Text}</color>";
            }
            else if (_peekingOriginal && spectatorAllowed)
            {
                _bodyText.text = $"<color=#F7D774>[Bản gốc]</color> <color=#{hex}>{_boundMessage.SenderName}:</color> <color=#C8C2B8>{_boundMessage.OriginalText}</color>";
            }
            else
            {
                string hint = spectatorAllowed ? " <color=#D49B35>(xem gốc)</color>" : "";
                _bodyText.text = $"<color=#9E9078>[{_boundMessage.Timestamp}]</color> <color=#9E93A8>{_boundMessage.Text}</color>{hint}";
            }

            if (_tradeCardRoot != null)
            {
                bool showCard = _boundMessage.HasTradeCard && !string.IsNullOrEmpty(_boundMessage.TradeSummary) && _boundMessage.Status == ChatMessageStatus.Active;
                _tradeCardRoot.SetActive(showCard);
                if (showCard && _tradeCardText != null)
                {
                    _tradeCardText.text = $"Trao đổi: {_boundMessage.TradeSummary}";
                }
            }
        }

        private void TogglePeek()
        {
            if (_boundMessage == null || _boundMessage.Status == ChatMessageStatus.Active) return;
            if (!ChatManager.HasInstance || !ChatManager.Instance.SpectatorRevealRecalled) return;
            _peekingOriginal = !_peekingOriginal;
            RefreshVisual();
        }
    }
}
