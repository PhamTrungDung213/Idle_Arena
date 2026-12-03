using System.IO;
using AIArena.Data;
using UnityEditor;
using UnityEngine;

namespace AIArena.Editor
{
    /// <summary>
    /// Generates all 12 starter Season RuleModifierSO assets + 4 Round Event RuleModifierSO assets
    /// under Assets/_Project/Configs/Seasons/ and wires them into SeasonConfig.asset (SPEC 4.6).
    /// </summary>
    public static class SeasonCatalogBuilder
    {
        public const string SeasonsDir = "Assets/_Project/Configs/Seasons";

        public static void BuildCatalog(SeasonConfigSO cfg)
        {
            if (cfg == null) return;
            if (!Directory.Exists(SeasonsDir)) Directory.CreateDirectory(SeasonsDir);

            Sprite iconCrown = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.DramaIconsDir}/Icon_SeasonCrown.png");
            Sprite iconRule = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.DramaIconsDir}/Icon_SeasonRule.png");
            Sprite iconEvt = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.DramaIconsDir}/Icon_RoundEvent.png");
            Sprite iconBetray = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.DramaIconsDir}/Icon_HlBetrayal.png");
            Sprite iconHit = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.DramaIconsDir}/Icon_HlBigHit.png");
            Sprite iconClutch = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.DramaIconsDir}/Icon_HlClutch.png");
            Sprite iconLoot = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.DramaIconsDir}/Icon_HlLoot.png");

            cfg.IconSeasonCrown = iconCrown ?? cfg.IconSeasonCrown;
            cfg.IconSeasonRule = iconRule ?? cfg.IconSeasonRule;
            cfg.IconRoundEvent = iconEvt ?? cfg.IconRoundEvent;

            cfg.SeasonModifiers.Clear();
            cfg.RoundEvents.Clear();

            // 1. Mùa Máu Loãng (Hồi máu x0.5, hút máu tắt)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_thin_blood", "Mùa Máu Loãng",
                "Hồi máu ×0.5, tắt hoàn toàn hiệu ứng hút máu.",
                RuleModifierCategory.Combat, RuleModifierTags.Aggressive | RuleModifierTags.Drama,
                isRoundEvent: false, blocksEvents: false, icon: iconHit ?? iconRule,
                classDelta: new[] { -0.07f, -0.02f, 0.05f, 0.04f },
                exclusive: System.Array.Empty<string>(),
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.HealingMult, Value = 0.50f },
                    new RuleEffect { EffectType = RuleEffectType.LifestealMult, Value = 0.00f }
                }));

            // 2. Mùa Bão Nguyên Tố (Sát thương phản ứng nguyên tố x1.4, Pháp Sư +7% ST nguyên tố)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_elemental_storm", "Mùa Bão Nguyên Tố",
                "Sát thương phản ứng nguyên tố ×1.4, sức mạnh nguyên tố Pháp Sư ×1.07.",
                RuleModifierCategory.Class, RuleModifierTags.Aggressive | RuleModifierTags.Drama,
                isRoundEvent: false, blocksEvents: false, icon: iconRule,
                classDelta: new[] { -0.02f, 0.06f, -0.02f, -0.02f },
                exclusive: System.Array.Empty<string>(),
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, SourceFilter = DamageSourceFilter.ElementalReaction, Value = 1.40f },
                    new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, ClassFilter = HeroClassType.Mage, Value = 1.07f }
                }));

            // 3. Mùa Tầm Xa (Tầm xa x1.10, Cận chiến x0.90)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_ranged_wind", "Mùa Tầm Xa",
                "Sát thương tầm xa ×1.10, sát thương cận chiến ×0.90.",
                RuleModifierCategory.Class, RuleModifierTags.Aggressive,
                isRoundEvent: false, blocksEvents: false, icon: iconRule,
                classDelta: new[] { -0.06f, 0.01f, 0.09f, -0.04f },
                exclusive: new[] { "season_iron_plate" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, SourceFilter = DamageSourceFilter.Ranged, Value = 1.10f },
                    new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, SourceFilter = DamageSourceFilter.Melee, Value = 0.90f }
                }));

            // 4. Mùa Giáp Sắt (DEF x1.20, ST chí mạng x0.80)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_iron_plate", "Mùa Giáp Sắt",
                "Hiệu quả Phòng Thủ ×1.20, sát thương chí mạng ×0.80.",
                RuleModifierCategory.Combat, RuleModifierTags.Defensive,
                isRoundEvent: false, blocksEvents: false, icon: iconClutch ?? iconRule,
                classDelta: new[] { 0.02f, 0.03f, -0.06f, 0.01f },
                exclusive: new[] { "season_extreme", "season_ranged_wind" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.StatMult, StatTarget = RuleStatTarget.Defense, Value = 1.20f },
                    new RuleEffect { EffectType = RuleEffectType.CritDamageMult, Value = 0.80f }
                }));

            // 5. Mùa Cực Đoan (+10% Crit, CritDmg x1.25, MaxHP x0.90)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_extreme", "Mùa Cực Đoan",
                "Tỉ lệ chí mạng +10%, sát thương chí mạng ×1.25, HP tối đa ×0.90.",
                RuleModifierCategory.Combat, RuleModifierTags.Drama | RuleModifierTags.Aggressive,
                isRoundEvent: false, blocksEvents: false, icon: iconHit ?? iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.04f, -0.04f },
                exclusive: new[] { "season_iron_plate" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.CritChanceAdd, Value = 0.10f },
                    new RuleEffect { EffectType = RuleEffectType.CritDamageMult, Value = 1.25f },
                    new RuleEffect { EffectType = RuleEffectType.StatMult, StatTarget = RuleStatTarget.MaxHp, Value = 0.90f }
                }));

            // 6. Mùa Chớp Nhoáng (Hồi chiêu -1 lượt)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_flash_cd", "Mùa Chớp Nhoáng",
                "Hồi chiêu tất cả kỹ năng giảm 1 lượt.",
                RuleModifierCategory.Combat, RuleModifierTags.Drama | RuleModifierTags.Aggressive,
                isRoundEvent: false, blocksEvents: false, icon: iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.00f, 0.00f },
                exclusive: System.Array.Empty<string>(),
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.CooldownDelta, ApplyToAllSkills = true, Value = -1f }
                }));

            // 7. Mùa Cấm Thuật (Cấm ngẫu nhiên 1 kỹ năng cả mùa bằng RNG seed khai mùa)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_forbidden_art", "Mùa Cấm Thuật",
                "Một kỹ năng ngẫu nhiên bị phong ấn suốt cả mùa.",
                RuleModifierCategory.Class, RuleModifierTags.Drama,
                isRoundEvent: false, blocksEvents: false, icon: iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.00f, 0.00f },
                exclusive: System.Array.Empty<string>(),
                effects: new[]
                {
                    new RuleEffect
                    {
                        EffectType = RuleEffectType.SkillRandomDisabled,
                        RandomSkillPool = new[]
                        {
                            CombatActionType.WarriorShieldBreaker,
                            CombatActionType.MageCastLightning,
                            CombatActionType.ArcherSnipeShot,
                            CombatActionType.PaladinShieldBash
                        }
                    }
                }));

            // 8. Mùa Vàng Ròng (Coin x1.40, Giá Shop x1.25)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_pure_gold", "Mùa Vàng Ròng",
                "Thu nhập Coin ×1.40, giá Shop ×1.25.",
                RuleModifierCategory.Economy, RuleModifierTags.Economy,
                isRoundEvent: false, blocksEvents: false, icon: iconLoot ?? iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.00f, 0.00f },
                exclusive: new[] { "season_scarcity" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.CoinGainMult, Value = 1.40f },
                    new RuleEffect { EffectType = RuleEffectType.ShopPriceMult, Value = 1.25f }
                }));

            // 9. Mùa Khan Hiếm (Giảm tỉ lệ đồ hiếm, nâng sàn độ hiếm Trade)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_scarcity", "Mùa Khan Hiếm",
                "Đồ hiếm rơi ít hơn, yêu cầu bậc hiếm khi Trao Đổi nâng cao.",
                RuleModifierCategory.Economy, RuleModifierTags.Economy | RuleModifierTags.Defensive,
                isRoundEvent: false, blocksEvents: false, icon: iconLoot ?? iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.00f, 0.00f },
                exclusive: new[] { "season_pure_gold" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.RarityWeightShift, Value = -0.35f },
                    new RuleEffect { EffectType = RuleEffectType.TradeRarityFloorDelta, Value = 1f }
                }));

            // 10. Mùa Phản Trắc (BackstabBonus x1.5, WantedKillReward x1.5)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_treachery", "Mùa Phản Trắc",
                "Sát thương phản bội ×1.5, thưởng hạ Truy Nã ×1.5.",
                RuleModifierCategory.Diplomacy, RuleModifierTags.Drama | RuleModifierTags.Diplomacy | RuleModifierTags.Aggressive,
                isRoundEvent: false, blocksEvents: false, icon: iconBetray ?? iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.00f, 0.00f },
                exclusive: new[] { "season_unity", "season_false_peace" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.DiplomacyParam, DiplomacyTarget = DiplomacyParamTarget.BackstabBonus, Value = 1.50f },
                    new RuleEffect { EffectType = RuleEffectType.DiplomacyParam, DiplomacyTarget = DiplomacyParamTarget.WantedKillReward, Value = 1.50f }
                }));

            // 11. Mùa Liên Thủ (FocusFireBonus x2.0, BackstabBonus x0.5)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_unity", "Mùa Liên Thủ",
                "Sát thương phối hợp Liên Minh ×2, sát thương phản bội ×0.5.",
                RuleModifierCategory.Diplomacy, RuleModifierTags.Diplomacy | RuleModifierTags.Defensive,
                isRoundEvent: false, blocksEvents: false, icon: iconClutch ?? iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.00f, 0.00f },
                exclusive: new[] { "season_treachery" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.DiplomacyParam, DiplomacyTarget = DiplomacyParamTarget.FocusFireBonus, Value = 2.00f },
                    new RuleEffect { EffectType = RuleEffectType.DiplomacyParam, DiplomacyTarget = DiplomacyParamTarget.BackstabBonus, Value = 0.50f }
                }));

            // 12. Mùa Hòa Bình Giả (CeasefireTurns x2, cấm lập hiệp ước lượt 1, chặn Sự kiện Vòng)
            cfg.SeasonModifiers.Add(CreateModifier(
                "season_false_peace", "Mùa Hòa Bình Giả",
                "Đình chiến kéo dài ×2, cấm lập hiệp ước lượt đầu, tạm khóa Sự kiện Vòng.",
                RuleModifierCategory.Diplomacy, RuleModifierTags.Diplomacy | RuleModifierTags.Drama,
                isRoundEvent: false, blocksEvents: true, icon: iconRule,
                classDelta: new[] { 0.00f, 0.00f, 0.00f, 0.00f },
                exclusive: new[] { "season_treachery" },
                effects: new[]
                {
                    new RuleEffect { EffectType = RuleEffectType.DiplomacyParam, DiplomacyTarget = DiplomacyParamTarget.CeasefireTurns, Value = 2.00f },
                    new RuleEffect { EffectType = RuleEffectType.DiplomacyParam, DiplomacyTarget = DiplomacyParamTarget.NoTurn1Pact, BoolValue = true }
                }));

            // ==== 4 ROUND EVENTS (1-Section duration) ====
            cfg.RoundEvents.Add(CreateModifier(
                "evt_golden_hour", "Giờ Vàng",
                "Vòng này mọi phần thưởng Coin ×1.5.",
                RuleModifierCategory.Economy, RuleModifierTags.Economy,
                isRoundEvent: true, blocksEvents: false, icon: iconEvt ?? iconLoot,
                classDelta: new[] { 0f, 0f, 0f, 0f },
                exclusive: System.Array.Empty<string>(),
                effects: new[] { new RuleEffect { EffectType = RuleEffectType.CoinGainMult, Value = 1.50f } }));

            cfg.RoundEvents.Add(CreateModifier(
                "evt_blood_eclipse", "Nguyệt Thực",
                "Vòng này toàn bộ sát thương ×1.15.",
                RuleModifierCategory.Combat, RuleModifierTags.Drama | RuleModifierTags.Aggressive,
                isRoundEvent: true, blocksEvents: false, icon: iconEvt ?? iconHit,
                classDelta: new[] { 0f, 0f, 0f, 0f },
                exclusive: System.Array.Empty<string>(),
                effects: new[] { new RuleEffect { EffectType = RuleEffectType.DamageDealtMult, Value = 1.15f } }));

            cfg.RoundEvents.Add(CreateModifier(
                "evt_crit_mist", "Sương Mù",
                "Vòng này tỉ lệ chí mạng toàn sân +8%.",
                RuleModifierCategory.Combat, RuleModifierTags.Drama,
                isRoundEvent: true, blocksEvents: false, icon: iconEvt ?? iconRule,
                classDelta: new[] { 0f, 0f, 0f, 0f },
                exclusive: System.Array.Empty<string>(),
                effects: new[] { new RuleEffect { EffectType = RuleEffectType.CritChanceAdd, Value = 0.08f } }));

            cfg.RoundEvents.Add(CreateModifier(
                "evt_martial_law", "Thiết Quân Luật",
                "Vòng này cấm hồi máu ở lượt đầu mỗi hiệp.",
                RuleModifierCategory.Combat, RuleModifierTags.Aggressive,
                isRoundEvent: true, blocksEvents: false, icon: iconEvt ?? iconRule,
                classDelta: new[] { 0f, 0f, 0f, 0f },
                exclusive: System.Array.Empty<string>(),
                effects: new[] { new RuleEffect { EffectType = RuleEffectType.NoTurn1Heal } }));

            EditorUtility.SetDirty(cfg);
        }

        private static RuleModifierSO CreateModifier(
            string id, string displayName, string description,
            RuleModifierCategory cat, RuleModifierTags tags,
            bool isRoundEvent, bool blocksEvents, Sprite icon,
            float[] classDelta, string[] exclusive, RuleEffect[] effects)
        {
            string path = $"{SeasonsDir}/{id}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<RuleModifierSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<RuleModifierSO>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.Id = id;
            asset.DisplayName = displayName;
            asset.Description = description;
            asset.Category = cat;
            asset.Tags = tags;
            asset.IsRoundEvent = isRoundEvent;
            asset.BlocksEvents = blocksEvents;
            asset.Enabled = true;
            asset.Icon = icon;
            asset.ClassPowerDelta = classDelta;
            asset.ExclusiveWith = exclusive;
            asset.Effects = effects;
            EditorUtility.SetDirty(asset);
            return asset;
        }
    }
}
