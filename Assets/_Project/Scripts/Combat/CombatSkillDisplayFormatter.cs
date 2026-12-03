using System.Collections.Generic;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Combat
{
    /// <summary>
    /// Formats minimalist Vietnamese skill names, elemental reaction predictions, telegraph colors,
    /// and ultra-compact 1-line Cooldown + Status strips for GĐ3 Combat HUD clarity.
    /// Pure read-only logic with zero mutation of combat state.
    /// </summary>
    public static class CombatSkillDisplayFormatter
    {
        public static string GetSkillShortName(CombatActionCommand cmd)
        {
            if (cmd == null) return "Đánh Thường";
            if (cmd.ActionType == CombatActionType.MageChannelCombo && cmd.ComboElements != null && cmd.ComboElements.Count >= 2)
            {
                var names = new List<string>(cmd.ComboElements.Count);
                for (int i = 0; i < cmd.ComboElements.Count; i++)
                {
                    names.Add(GetElementShortVi(cmd.ComboElements[i]));
                }
                return $"Tích {string.Join("+", names)}";
            }

            return GetSkillShortName(cmd.ActionType);
        }

        public static string GetSkillShortName(CombatActionType actionType) => actionType switch
        {
            CombatActionType.BasicAttack => "Đánh Thường",
            CombatActionType.WarriorSplitAttack => "Càn Quét",
            CombatActionType.WarriorShieldBreaker => "Phá Giáp",
            CombatActionType.MageCastFire => "Cầu Lửa",
            CombatActionType.MageCastWater => "Sóng Nước",
            CombatActionType.MageCastLightning => "Thiên Lôi",
            CombatActionType.MageHealTarget => "Hồi Máu",
            CombatActionType.MageChannelCombo => "Tích Combo",
            CombatActionType.ArcherMultiShot => "Đa Tiễn",
            CombatActionType.ArcherSnipeShot => "Bắn Tỉa",
            CombatActionType.ArcherMarkedShot => "Tên Đánh Dấu",
            CombatActionType.PaladinRaiseShield => "Dựng Khiên",
            CombatActionType.PaladinShieldBash => "Đập Khiên",
            CombatActionType.PaladinHealTarget => "Hồi Phục",
            _ => "Tấn Công"
        };

        public static string GetElementShortVi(MageElement el) => el switch
        {
            MageElement.Fire => "Lửa",
            MageElement.Water => "Nước",
            MageElement.Lightning => "Sét",
            _ => el.ToString()
        };

        /// <summary>
        /// Predicts visible combat reactions/counters right before a skill lands so the player sees
        /// [BỐC HƠI!], [QUÁ TẢI!], [ĐIỆN CẢM!], or [PHÁ KHIÊN!] during the pre-cast telegraph beat.
        /// </summary>
        public static string PredictReactionTag(CombatActionCommand cmd, IReadOnlyList<HeroUnit> allUnits)
        {
            if (cmd == null || cmd.TargetAiIds == null || cmd.TargetAiIds.Count == 0 || allUnits == null)
                return string.Empty;

            HeroUnit primary = CombatResolver.FindById(allUnits, cmd.TargetAiIds[0]);
            if (primary == null || !primary.IsAlive) return string.Empty;

            switch (cmd.ActionType)
            {
                case CombatActionType.MageCastFire:
                    if (primary.Status.IsWetOrDebuffed) return "[BỐC HƠI!]";
                    return string.Empty;

                case CombatActionType.MageCastWater:
                    if (primary.Status.IsBurning) return "[BỐC HƠI!]";
                    return string.Empty;

                case CombatActionType.MageCastLightning:
                    if (primary.Status.IsBurning) return "[QUÁ TẢI!]";
                    if (primary.Status.IsWetOrDebuffed) return "[ĐIỆN CẢM!]";
                    if (primary.IsShieldActive || primary.FirstHitBlockCharges > 0) return "[PHÁ KHIÊN!]";
                    return string.Empty;

                case CombatActionType.WarriorShieldBreaker:
                    if (primary.IsShieldActive) return "[PHÁ KHIÊN!]";
                    return string.Empty;

                default:
                    return string.Empty;
            }
        }

        public static Color GetActionAccentColor(CombatActionType actionType, string reactionTag = "")
        {
            if (!string.IsNullOrEmpty(reactionTag))
            {
                if (reactionTag.Contains("QUÁ TẢI")) return new Color(1.00f, 0.45f, 0.20f, 1f);
                if (reactionTag.Contains("BỐC HƠI")) return new Color(1.00f, 0.68f, 0.25f, 1f);
                if (reactionTag.Contains("ĐIỆN CẢM")) return new Color(0.55f, 0.78f, 1.00f, 1f);
                if (reactionTag.Contains("PHÁ KHIÊN")) return new Color(1.00f, 0.84f, 0.28f, 1f);
            }

            return actionType switch
            {
                CombatActionType.MageHealTarget or CombatActionType.PaladinHealTarget => new Color(0.32f, 0.92f, 0.50f, 1f),
                CombatActionType.PaladinRaiseShield => new Color(0.36f, 0.88f, 0.92f, 1f),
                CombatActionType.PaladinShieldBash => new Color(0.95f, 0.78f, 0.35f, 1f),
                CombatActionType.MageCastFire => new Color(1.00f, 0.46f, 0.26f, 1f),
                CombatActionType.MageCastWater => new Color(0.35f, 0.76f, 1.00f, 1f),
                CombatActionType.MageCastLightning => new Color(0.78f, 0.62f, 1.00f, 1f),
                CombatActionType.MageChannelCombo => new Color(0.86f, 0.46f, 1.00f, 1f),
                CombatActionType.ArcherMarkedShot => new Color(1.00f, 0.38f, 0.54f, 1f),
                CombatActionType.ArcherSnipeShot or CombatActionType.ArcherMultiShot => new Color(0.98f, 0.80f, 0.32f, 1f),
                CombatActionType.WarriorShieldBreaker or CombatActionType.WarriorSplitAttack => new Color(1.00f, 0.36f, 0.30f, 1f),
                _ => new Color(0.95f, 0.84f, 0.50f, 1f)
            };
        }

        /// <summary>
        /// Formats a minimalist 1-line skill readiness + active debuff strip for one Corner HUD in GĐ3 Combat.
        /// </summary>
        public static string FormatCompactSkillAndStatusStrip(IHeroReadOnlyView h)
        {
            if (h == null) return string.Empty;
            if (h.IsEliminatedThisRound) return "<color=#FF5C6C>Đứng ngoài Hiệp 1</color>";
            if (!h.IsAlive) return "<color=#80778F>Đã gục (KO)</color>";

            string skillPart;
            switch (h.ClassType)
            {
                case HeroClassType.Warrior:
                {
                    string sb = FormatReadyOrCd("Phá Giáp", h.WarriorShieldBreakerCooldown);
                    skillPart = h.IsBerserk
                        ? $"{sb} · <color=#FF5A45><b>Cuồng Loạn</b></color>"
                        : sb;
                    break;
                }

                case HeroClassType.Mage:
                {
                    if (h.IsChannelingCombo && h.ChanneledElementsView != null && h.ChanneledElementsView.Count >= 2)
                    {
                        var els = new List<string>(h.ChanneledElementsView.Count);
                        for (int i = 0; i < h.ChanneledElementsView.Count; i++) els.Add(GetElementShortVi(h.ChanneledElementsView[i]));
                        skillPart = $"<color=#D18BFF><b>Tích: {string.Join("+", els)}</b></color>";
                    }
                    else
                    {
                        string f = h.FireCooldown <= 0 ? "<color=#FF7849><b>Lửa</b></color>" : $"<color=#7E758C>Lửa({h.FireCooldown})</color>";
                        string w = h.WaterCooldown <= 0 ? "<color=#5AC8FA><b>Nước</b></color>" : $"<color=#7E758C>Nước({h.WaterCooldown})</color>";
                        string l = h.LightningCooldown <= 0 ? "<color=#C49BFF><b>Sét</b></color>" : $"<color=#7E758C>Sét({h.LightningCooldown})</color>";
                        string hl = h.MageHealCooldown <= 0 ? "<color=#4ADE80><b>Hồi</b></color>" : $"<color=#7E758C>Hồi({h.MageHealCooldown})</color>";
                        skillPart = $"{f} · {w} · {l} · {hl}";
                    }
                    break;
                }

                case HeroClassType.Archer:
                {
                    string mk = FormatReadyOrCd("Đánh Dấu", h.ArcherMarkedShotCooldown);
                    string sn = FormatReadyOrCd("Bắn Tỉa", h.ArcherSnipeCooldown);
                    skillPart = $"{mk} · {sn}";
                    break;
                }

                case HeroClassType.Paladin:
                {
                    string sh = h.IsShieldActive
                        ? $"<color=#5CE1E6><b>Khiên:{h.ShieldRemainingRounds}v</b></color>"
                        : FormatReadyOrCd("Khiên", h.PaladinShieldCooldown);
                    string bash = FormatReadyOrCd("Đập", h.PaladinShieldBashCooldown);
                    skillPart = $"{sh} · {bash}";
                    break;
                }

                default:
                    skillPart = string.Empty;
                    break;
            }

            string debuffs = BuildCompactDebuffTags(h);
            return string.IsNullOrEmpty(debuffs) ? skillPart : $"{skillPart}  {debuffs}";
        }

        private static string FormatReadyOrCd(string label, int cd)
        {
            return cd <= 0
                ? $"{label}:<color=#4ADE80>Sẵn</color>"
                : $"{label}:<color=#9E93AD>{cd}L</color>";
        }

        private static string BuildCompactDebuffTags(IHeroReadOnlyView h)
        {
            var tags = new List<string>(4);
            if (h.IsBurning) tags.Add("<color=#FF7849>[Cháy]</color>");
            if (h.IsMarked) tags.Add("<color=#FF4D6D>[Đánh Dấu]</color>");
            if (h.IsArmorBroken) tags.Add("<color=#F5A623>[Vỡ Giáp]</color>");
            if (h.IsAttackDebuffed) tags.Add("<color=#66C2FF>[Giảm ATK]</color>");
            if (h.IsCritDebuffed) tags.Add("<color=#C77DFF>[Giảm CM]</color>");
            return tags.Count > 0 ? string.Join(" ", tags) : string.Empty;
        }
    }
}
