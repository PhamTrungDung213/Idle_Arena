using System.Collections.Generic;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Compact bottom-center Combat HUD displaying BOTH:
    /// 1. Live Skill Telegraph / Active Cast line with crisp 128x128 RPG Skill Icon.
    /// 2. D6 Turn Order ribbon showing whose turn is active and who acts next.
    /// Strictly sized between the bottom Corner HUD cards with zero overlap.
    /// </summary>
    public sealed class CombatTurnStripView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _turnOrderText;
        [SerializeField] private TMP_Text _actionStatusText;
        [SerializeField] private Image _actionSkillIcon;

        private int[] _order;
        private Dictionary<int, int> _rolls;
        private int _activeAiId = -1;

        public void Wire(TMP_Text text, TMP_Text actionStatusText = null, Image actionSkillIcon = null)
        {
            _turnOrderText = text;
            _actionStatusText = actionStatusText;
            _actionSkillIcon = actionSkillIcon;
        }

        private void OnEnable()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<DiceRolledEvent>(OnDiceRolled);
            bus.Subscribe<TurnStartedEvent>(OnTurnStarted);
            bus.Subscribe<CombatActionTelegraphEvent>(OnCombatTelegraph);
            bus.Subscribe<RoundEndedEvent>(OnRoundEnded);
            if (_actionStatusText != null)
            {
                _actionStatusText.text = "<color=#C2B89E><i>Đang chuẩn bị vào lượt giao chiến…</i></color>";
            }
            if (_actionSkillIcon != null) _actionSkillIcon.enabled = false;
            Refresh();
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);
            bus.Unsubscribe<TurnStartedEvent>(OnTurnStarted);
            bus.Unsubscribe<CombatActionTelegraphEvent>(OnCombatTelegraph);
            bus.Unsubscribe<RoundEndedEvent>(OnRoundEnded);
        }

        private void OnDiceRolled(DiceRolledEvent e)
        {
            _order = e.AiOrder;
            _rolls = e.RollByAiId;
            if (_actionStatusText != null)
            {
                _actionStatusText.text = "<color=#EBCC82>Đã gieo xúc xắc lượt đánh — sẵn sàng ra chiêu!</color>";
            }
            Refresh();
        }

        private void OnTurnStarted(TurnStartedEvent e)
        {
            _activeAiId = e.ActiveAiId;
            Refresh();
        }

        private void OnRoundEnded(RoundEndedEvent e)
        {
            if (_actionStatusText != null)
            {
                string winName = e.WinnerAiId >= 0 && SectionController.HasInstance
                    ? SectionController.Instance.GetAgent(e.WinnerAiId)?.DisplayName ?? $"AI#{e.WinnerAiId}"
                    : "";
                _actionStatusText.text = !string.IsNullOrEmpty(winName)
                    ? $"<color=#F7D774><b>Kết thúc hiệp: {winName} thắng!</b></color>"
                    : "<color=#B9A98C>Kết thúc hiệp.</color>";
            }
        }

        private void OnCombatTelegraph(CombatActionTelegraphEvent e)
        {
            if (_actionStatusText == null || !SectionController.HasInstance) return;
            var actor = SectionController.Instance.GetAgent(e.ActorAiId);
            string actorName = actor != null ? actor.DisplayName : $"AI#{e.ActorAiId}";
            string actorHex = actor != null ? ColorUtility.ToHtmlStringRGB(actor.Personality.ThemeColor) : "F6ECD8";
            Color accent = CombatSkillDisplayFormatter.GetActionAccentColor(e.ActionType, e.ReactionTag);
            string skillHex = ColorUtility.ToHtmlStringRGB(accent);
            string reactPart = string.IsNullOrEmpty(e.ReactionTag) ? "" : $" <color=#{skillHex}><b>{e.ReactionTag}</b></color>";

            if (_actionSkillIcon != null)
            {
                Sprite icon = SectionController.Instance.Database?.SkillIcons != null
                    ? SectionController.Instance.Database.SkillIcons.GetActionIcon(e.ActionType)
                    : null;
                _actionSkillIcon.sprite = icon;
                _actionSkillIcon.enabled = icon != null;
            }

            if (!e.IsExecuting)
            {
                string prefix = e.IsFollowUp ? "<color=#D18BFF>Chiêu 2:</color>" : "<color=#F7D774>Sắp dùng:</color>";
                string targets = BuildTargetNames(e.ActorAiId, e.TargetAiIds);
                string arrowTarget = string.IsNullOrEmpty(targets) ? "" : $" → {targets}";
                _actionStatusText.text = $"{prefix} <color=#{actorHex}><b>{actorName}</b></color> · <color=#{skillHex}><b>{e.SkillShortName}</b></color>{arrowTarget}{reactPart}";
            }
            else
            {
                string prefix = e.IsFollowUp ? "<color=#D18BFF>Tung chiêu 2:</color>" : "<color=#4ADE80>Đang tung:</color>";
                if (!string.IsNullOrWhiteSpace(e.SummaryText))
                {
                    _actionStatusText.text = $"{prefix} {e.SummaryText}";
                }
                else
                {
                    string targets = BuildTargetNames(e.ActorAiId, e.TargetAiIds);
                    string arrowTarget = string.IsNullOrEmpty(targets) ? "" : $" → {targets}";
                    _actionStatusText.text = $"{prefix} <color=#{actorHex}><b>{actorName}</b></color> · <color=#{skillHex}><b>{e.SkillShortName}</b></color>{arrowTarget}{reactPart}";
                }
            }
        }

        private static string BuildTargetNames(int actorAiId, int[] targetIds)
        {
            if (targetIds == null || targetIds.Length == 0 || !SectionController.HasInstance) return string.Empty;
            var names = new List<string>(targetIds.Length);
            for (int i = 0; i < targetIds.Length; i++)
            {
                int tid = targetIds[i];
                if (tid == actorAiId)
                {
                    names.Add("bản thân");
                }
                else
                {
                    var t = SectionController.Instance.GetAgent(tid);
                    if (t != null) names.Add(t.DisplayName);
                }
            }
            return string.Join(", ", names);
        }

        private void Refresh()
        {
            if (_turnOrderText == null) return;
            if (_order == null || _order.Length == 0 || !SectionController.HasInstance)
            {
                _turnOrderText.text = "<color=#B9A98C>Đang gieo xúc xắc lượt đánh…</color>";
                return;
            }

            var parts = new List<string>(_order.Length);
            for (int i = 0; i < _order.Length; i++)
            {
                int id = _order[i];
                var a = SectionController.Instance.GetAgent(id);
                if (a == null) continue;
                int roll = _rolls != null && _rolls.TryGetValue(id, out int r) ? r : 0;
                string name = a.DisplayName;
                if (!a.Hero.IsAlive)
                {
                    parts.Add($"<color=#70667E><s>{name}</s></color>");
                }
                else if (id == _activeAiId)
                {
                    parts.Add($"<color=#F7D774><b>{name} ({roll})</b></color>");
                }
                else
                {
                    parts.Add($"<color=#F6ECD8>{name} ({roll})</color>");
                }
            }

            _turnOrderText.text = $"<color=#D49B35><b>Lượt:</b></color> {string.Join(" → ", parts)}";
        }
    }
}
