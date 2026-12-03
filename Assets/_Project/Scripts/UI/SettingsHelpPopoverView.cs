using AIArena.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Compact centered Dark Fantasy help popover opened by '?' info buttons inside Settings.
    /// Click outside backdrop or 'Đóng' to dismiss cleanly.
    /// </summary>
    public sealed class SettingsHelpPopoverView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _bodyText;
        [SerializeField] private Button _closeButton;
        [SerializeField] private Button _backdropButton;

        public void Wire(TMP_Text title, TMP_Text body, Button closeBtn, Button backdropBtn)
        {
            _titleText = title;
            _bodyText = body;
            _closeButton = closeBtn;
            _backdropButton = backdropBtn;
        }

        private void Awake()
        {
            if (_closeButton != null) _closeButton.onClick.AddListener(Hide);
            if (_backdropButton != null) _backdropButton.onClick.AddListener(Hide);
        }

        public void Show(string title, string body)
        {
            AudioManager.Instance?.PlayUiClick();
            if (_titleText != null) _titleText.text = title;
            if (_bodyText != null) _bodyText.text = body;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }
    }
}
