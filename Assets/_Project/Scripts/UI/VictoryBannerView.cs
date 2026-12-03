using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    public sealed class VictoryBannerView : MonoBehaviour
    {
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private Image _champAvatar;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _statsText;

        public void Wire(GameObject panelRoot, Image avatar, TMP_Text title, TMP_Text stats)
        {
            _panelRoot = panelRoot;
            _champAvatar = avatar;
            _titleText = title;
            _statsText = stats;
        }

        private void Awake()
        {
            if (_panelRoot != null) _panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            EventBus.Instance.Subscribe<SectionVictoryEvent>(OnVictory);
            EventBus.Instance.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnDisable()
        {
            EventBus.Instance.Unsubscribe<SectionVictoryEvent>(OnVictory);
            EventBus.Instance.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnVictory(SectionVictoryEvent e)
        {
            if (!SectionController.HasInstance) return;
            var champ = SectionController.Instance.GetAgent(e.WinnerAiId);
            if (champ == null) return;

            if (_panelRoot != null) _panelRoot.SetActive(true);
            if (_champAvatar != null) _champAvatar.sprite = champ.Personality.AvatarSprite;
            if (_titleText != null) _titleText.text = $"QUÁN QUÂN SECTION #{e.SectionNumber}: {champ.DisplayName}";
            if (_statsText != null)
            {
                _statsText.text = $"Phần thưởng: <color=#5CE1E6>+{e.VCoinAwarded} VCoin</color> (Tổng {champ.Hero.Wallet.VCoin} VCoin)\n" +
                                  $"Tổng ST Section: {champ.Hero.SectionDamageDealt} · Hạ gục: {champ.Hero.SectionKills} · Lối chơi: <color=#F7D774>{champ.Memory.LearnedPlaystyleTag}</color>";
            }
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            if (e.CurrentPhase != GamePhaseType.SectionEnd && _panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }
        }
    }
}
