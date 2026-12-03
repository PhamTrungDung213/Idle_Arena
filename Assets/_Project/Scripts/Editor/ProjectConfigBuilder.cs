using System.Collections.Generic;
using AIArena.Data;
using UnityEditor;
using UnityEngine;

namespace AIArena.Editor
{
    /// <summary>
    /// Generates all ScriptableObject configs cleanly under Assets/_Project/Configs/:
    /// 4 Hero Classes, 56 Weapons (14 per family: 5 Common, 4 Rare, 3 Epic, 2 Legendary),
    /// 3 Consumables, 4 AI Personalities, Vietnamese Dialogue Bank, Audio/VFX/Graphics/Window/Ollama/Master DB.
    /// </summary>
    public static class ProjectConfigBuilder
    {
        private const string ConfigRoot = "Assets/_Project/Configs";
        private const string SpriteRoot = "Assets/_Project/Art/Sprites";
        private const string AudioRoot = "Assets/_Project/Audio";

        [MenuItem("Tools/AI Arena/2. Generate All ScriptableObject Configs (56 Weapons + AI + Rules)")]
        public static GameDatabaseConfig GenerateAllConfigs()
        {
            var rules = LoadOrCreate<GameRulesConfig>($"{ConfigRoot}/Game/GameRulesConfig.asset");
            var economy = LoadOrCreate<EconomyConfig>($"{ConfigRoot}/Game/EconomyConfig.asset");
            var graphics = LoadOrCreate<GraphicsTierConfig>($"{ConfigRoot}/Game/GraphicsTierConfig.asset");
            var windows = LoadOrCreate<WindowPresetsConfig>($"{ConfigRoot}/Game/WindowPresetsConfig.asset");
            SyncDefaultWindowPresets(windows);
            var theme = LoadOrCreate<FantasyThemeConfig>($"{ConfigRoot}/Game/FantasyThemeConfig.asset");
            SyncFantasyThemeColors(theme);
            var ollama = LoadOrCreate<OllamaConfig>($"{ConfigRoot}/AI/OllamaConfig.asset");
            var intentCfg = LoadOrCreate<IntentConfigSO>($"{ConfigRoot}/AI/IntentConfig.asset");
            var diplomacyCfg = LoadOrCreate<DiplomacyConfigSO>($"{ConfigRoot}/AI/DiplomacyConfig.asset");
            var oppModelCfg = LoadOrCreate<OpponentModelConfigSO>($"{ConfigRoot}/AI/OpponentModelConfig.asset");
            var hlCfg = LoadOrCreate<HighlightAndCommentaryConfigSO>($"{ConfigRoot}/AI/HighlightAndCommentaryConfig.asset");
            if (!System.IO.Directory.Exists($"{ConfigRoot}/Seasons")) System.IO.Directory.CreateDirectory($"{ConfigRoot}/Seasons");
            var seasonCfg = LoadOrCreate<SeasonConfigSO>($"{ConfigRoot}/Seasons/SeasonConfig.asset");
            SeasonCatalogBuilder.BuildCatalog(seasonCfg);
            var vfxLib = LoadOrCreate<VFXLibraryConfig>($"{ConfigRoot}/VFX/VFXLibraryConfig.asset");
            var audioLib = BuildAudioLibrary();
            var classes = BuildHeroClasses();
            var weapons = Build56Weapons();
            var consumables = BuildConsumables();
            var personalities = BuildPersonalities();
            var dialogues = BuildVietnameseDialogueBank();

            var db = LoadOrCreate<GameDatabaseConfig>($"{ConfigRoot}/Game/GameDatabaseConfig.asset");
            db.Rules = rules;
            db.Economy = economy;
            db.GraphicsTiers = graphics;
            db.WindowPresets = windows;
            db.AudioLibrary = audioLib;
            db.VFXLibrary = vfxLib;
            db.Ollama = ollama;
            db.DialogueBank = dialogues;
            db.FantasyTheme = theme;
            db.IntentConfig = intentCfg;
            db.DiplomacyConfig = diplomacyCfg;
            db.OpponentModelConfig = oppModelCfg;
            db.HighlightConfig = hlCfg;
            db.SeasonConfig = seasonCfg;
            db.HeroClasses = classes;
            db.Weapons = weapons;
            db.Consumables = consumables;
            db.Personalities = personalities;

            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[AI Arena] Generated Config Database: {classes.Count} classes, {weapons.Count} weapons, {consumables.Count} consumables, {personalities.Count} personalities, {dialogues.Groups.Count} dialogue groups.");
            return db;
        }

        private static void SyncFantasyThemeColors(FantasyThemeConfig t)
        {
            if (t == null) return;
            t.ObsidianBg = new Color(0.078f, 0.098f, 0.137f, 0.96f);
            t.DeepPlumSlate = new Color(0.110f, 0.133f, 0.208f, 0.96f);
            t.ModalBackdrop = new Color(0.059f, 0.071f, 0.114f, 0.98f);
            t.ChatRowBg = new Color(0.095f, 0.118f, 0.180f, 0.68f);
            t.BurnishedGold = new Color(0.710f, 0.431f, 0.251f, 1f);
            t.GoldHighlight = new Color(0.980f, 0.722f, 0.286f, 1f);
            t.DarkGoldShadow = new Color(0.290f, 0.153f, 0.125f, 1f);
            t.ActiveCardTint = new Color(1.000f, 0.950f, 0.780f, 1f);
            t.InactiveCardTint = new Color(0.940f, 0.940f, 0.970f, 0.99f);
            t.ParchmentText = new Color(0.984f, 0.953f, 0.706f, 1f);
            t.MutedParchment = new Color(0.760f, 0.720f, 0.620f, 1f);
            t.InkOnParchment = new Color(0.059f, 0.071f, 0.114f, 1f);
            EditorUtility.SetDirty(t);
        }

        private static void SyncDefaultWindowPresets(WindowPresetsConfig windows)
        {
            if (windows == null) return;
            windows.DefaultPresetIndex = 0;
            windows.Presets = new List<WindowPreset>
            {
                new WindowPreset { Name = "Vuông Tiêu Chuẩn 720×720 (Mặc định)", Width = 720, Height = 720, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
                new WindowPreset { Name = "Vuông Gọn 640×640 (2× Pixel)", Width = 640, Height = 640, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.BottomRight },
                new WindowPreset { Name = "Vuông Vừa 840×840", Width = 840, Height = 840, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
                new WindowPreset { Name = "Vuông Lớn 960×960 (3× Pixel)", Width = 960, Height = 960, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
                new WindowPreset { Name = "Vuông Rất Lớn 1024×1024", Width = 1024, Height = 1024, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
                new WindowPreset { Name = "Vuông Siêu Lớn 1120×1120", Width = 1120, Height = 1120, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree },
                new WindowPreset { Name = "Vuông 2K/4K 1280×1280 (4× Pixel)", Width = 1280, Height = 1280, LayoutMode = WindowLayoutMode.CornerBox, DefaultAnchor = WindowAnchorMode.CenterFree }
            };
            EditorUtility.SetDirty(windows);
        }

        private static List<HeroClassConfig> BuildHeroClasses()
        {
            var list = new List<HeroClassConfig>(4);

            var war = LoadOrCreate<HeroClassConfig>($"{ConfigRoot}/Classes/Class_Warrior.asset");
            war.ClassType = HeroClassType.Warrior;
            war.DisplayName = "Chiến Binh";
            war.Description = "Đấu sĩ phá giáp & hút máu. Chiêu Phá Giáp xuyên 40% giáp và đập vỡ 35% tích tụ Khiên Hiệp Sĩ. Dưới 50% HP vào Cuồng Loạn (-8% ST nhận, mở Càn Quét chọn 2 mục tiêu).";
            war.PreferredWeaponType = WeaponType.Sword;
            war.ClassAccentColor = new Color(0.92f, 0.32f, 0.30f);
            war.HeroSprite = LoadSprite($"{SpriteRoot}/Heroes/Hero_Warrior.png");
            war.MaxHp = 134; war.BaseAttack = 16; war.BaseDefense = 8; war.MaxMana = 0;
            war.WarriorLifestealRatio = 0.20f;
            war.WarriorMissingHpDamagePerPercent = 0.0080f;
            war.WarriorBerserkHpThreshold = 0.50f;
            war.WarriorBerserkDamageReduction = 0.08f;
            war.WarriorSplitAttackDamageRatio = 0.68f;
            war.WarriorShieldBreakerCooldown = 3;
            war.WarriorShieldBreakerMultiplier = 1.18f;
            war.WarriorShieldBreakerArmorPierce = 0.40f;
            war.WarriorShieldBreakerShieldShred = 0.35f;
            war.WarriorArmorBreakPercent = 0.28f;
            war.WarriorArmorBreakTurns = 2;
            EditorUtility.SetDirty(war);
            list.Add(war);

            var mage = LoadOrCreate<HeroClassConfig>($"{ConfigRoot}/Classes/Class_Mage.asset");
            mage.ClassType = HeroClassType.Mage;
            mage.DisplayName = "Pháp Sư";
            mage.Description = "Nguyên tố sư kích nổ Phản Ứng Tức Thì: Bốc Hơi (Lửa+Nước: +15% ST & +10 MP), Quá Tải (Lửa+Sét), Điện Cảm (Nước+Sét: lan 30%). Cầm Trượng đúng class tăng hồi Mana & kích hoạt Lá Chắn Pháp Lực (-12% ST khi ≥35% MP).";
            mage.PreferredWeaponType = WeaponType.Staff;
            mage.ClassAccentColor = new Color(0.56f, 0.45f, 0.96f);
            mage.HeroSprite = LoadSprite($"{SpriteRoot}/Heroes/Hero_Mage.png");
            mage.MaxHp = 116; mage.BaseAttack = 15; mage.BaseDefense = 6; mage.MaxMana = 80;
            mage.ManaRegenPerTurn = 24; mage.BasicAttackManaGain = 18;
            mage.FireManaCost = 35; mage.FireCooldown = 1; mage.FireDamageMultiplier = 1.40f; mage.FireBurnDamagePerTurn = 4; mage.FireBurnAtkScaling = 0.22f; mage.FireBurnTurns = 2;
            mage.WaterManaCost = 30; mage.WaterCooldown = 1; mage.WaterDamageMultiplier = 1.20f; mage.WaterAttackDebuffPercent = 0.20f; mage.WaterDebuffTurns = 2; mage.WaterSynergyManaGain = 10;
            mage.LightningManaCost = 40; mage.LightningCooldown = 1; mage.LightningDamageMultiplier = 1.54f; mage.LightningArmorPierce = 0.65f; mage.LightningVsShieldBonus = 0.25f;
            mage.MageHealManaCost = 35; mage.MageHealCooldown = 1; mage.MageHealAmount = 12; mage.MageHealMaxHpPercent = 0.12f;
            mage.MageVaporizeBonusPercent = 0.15f;
            mage.MageElectroChargeSplashRatio = 0.30f;
            mage.MageOverloadBurnDetonateMult = 1.15f;
            mage.MageArcaneWardDrPercent = 0.12f;
            mage.MageArcaneWardManaThreshold = 0.35f;
            mage.StaffTierManaRegenBonus = new[] { 4, 4, 5, 7 };
            mage.MageMaxSkillsPerTurn = 2; mage.MageMultiCastDelaySeconds = 1.0f;
            EditorUtility.SetDirty(mage);
            list.Add(mage);

            var arc = LoadOrCreate<HeroClassConfig>($"{ConfigRoot}/Classes/Class_Archer.asset");
            arc.ClassType = HeroClassType.Archer;
            arc.DisplayName = "Xạ Thủ";
            arc.Description = "Thiện xạ đánh dấu & kết liễu (đòn tầm xa bỏ qua Gai). Chọn Bắn Nhanh, Bắn Tỉa xuyên giáp, Tên Đánh Dấu (+20% ST nhận từ mọi nguồn), hoặc Liên Tiễn 2–3 mục tiêu né đồng minh.";
            arc.PreferredWeaponType = WeaponType.Bow;
            arc.ClassAccentColor = new Color(0.32f, 0.85f, 0.48f);
            arc.HeroSprite = LoadSprite($"{SpriteRoot}/Heroes/Hero_Archer.png");
            arc.MaxHp = 126; arc.BaseAttack = 17; arc.BaseDefense = 6; arc.MaxMana = 0;
            arc.ArcherMultiShotTargets = 3;
            arc.ArcherMultiShotDamageMultiplier = 0.72f;
            arc.ArcherSnipeDamageMultiplier = 1.68f;
            arc.ArcherSnipeCooldown = 1;
            arc.ArcherBonusCritChance = 0.20f;
            arc.ArcherMarkedShotCooldown = 2;
            arc.ArcherMarkedShotMultiplier = 1.20f;
            arc.ArcherMarkBonusDamagePercent = 0.20f;
            arc.ArcherMarkTurns = 2;
            EditorUtility.SetDirty(arc);
            list.Add(arc);

            var pal = LoadOrCreate<HeroClassConfig>($"{ConfigRoot}/Classes/Class_Paladin.asset");
            pal.ClassType = HeroClassType.Paladin;
            pal.DisplayName = "Hiệp Sĩ";
            pal.Description = "Vệ thần phản công chiến thuật. Dựng Khiên Thánh 3 vòng (nổ 100% lên kẻ đánh Khiên, 45% dư chấn người né) + chiêu Đập Khiên giảm Công/Chí Mạng và ngắt Combo Pháp Sư.";
            pal.PreferredWeaponType = WeaponType.Shield;
            pal.ClassAccentColor = new Color(0.96f, 0.80f, 0.28f);
            pal.HeroSprite = LoadSprite($"{SpriteRoot}/Heroes/Hero_Paladin.png");
            pal.MaxHp = 144; pal.BaseAttack = 15; pal.BaseDefense = 8; pal.MaxMana = 0;
            pal.PaladinShieldDurationRounds = 3;
            pal.PaladinShieldCooldown = 2;
            pal.PaladinShieldDamageReduction = 0.30f;
            pal.PaladinShieldDetonationMultiplier = 0.75f;
            pal.PaladinNonAttackerDetonationRatio = 0.45f;
            pal.PaladinShieldBashCooldown = 2;
            pal.PaladinShieldBashAtkMultiplier = 1.25f;
            pal.PaladinShieldBashDefMultiplier = 0.55f;
            pal.PaladinShieldBashDebuffPercent = 0.20f;
            pal.PaladinHealAmount = 0;
            pal.PaladinHealCooldown = 0;
            EditorUtility.SetDirty(pal);
            list.Add(pal);

            return list;
        }

        private static List<WeaponConfig> Build56Weapons()
        {
            var all = new List<WeaponConfig>(56);

            // 14 Swords (Warrior): 5 Common, 4 Rare, 3 Epic, 2 Legendary
            AddFamily(all, WeaponType.Sword, HeroClassType.Warrior, "Swords", "Sword",
                new[] { "Kiếm Sắt Cũ", "Đao Tập Sự", "Kiếm Ngắn Rỉ", "Trường Kiếm Thép", "Đoản Kiếm Đá" },
                new[] { "Kiếm Huyết Nguyệt", "Đại Đao Chiến Trận", "Kiếm Lửa Bùng", "Thanh Kiếm Cuồng Phong" },
                new[] { "Ma Kiếm Hút Hồn", "Trọng Kiếm Đồ Long", "Lưỡi Đao Bất Diệt" },
                new[] { "Thánh Kiếm Excalibur Đỏ", "Thần Kiếm Khát Máu Cổ Đại" },
                WeaponSpecialEffectType.BonusLifestealPercent, WeaponSpecialEffectType.ExecuteLowHpPercent);

            // 14 Staves (Mage): 5 Common, 4 Rare, 3 Epic, 2 Legendary (BonusSpellPower on Rare/Epic/Legendary so Epic never drops off!)
            AddFamily(all, WeaponType.Staff, HeroClassType.Mage, "Staves", "Staff",
                new[] { "Gậy Gỗ Sồi", "Trượng Phép Nhỏ", "Cành Cây Cổ Thụ", "Gậy Thủy Tinh", "Trượng Tân Thủ" },
                new[] { "Gậy Ngọn Lửa", "Trượng Dòng Chảy", "Quyền Trượng Sấm Sét", "Gậy Pha Lê Xanh" },
                new[] { "Trượng Tam Nguyên Tố", "Ma Trượng Tinh Vân", "Quyền Trượng Hư Không" },
                new[] { "Thần Trượng Hỗn Mang", "Quyền Trượng Vĩnh Hằng" },
                WeaponSpecialEffectType.BonusSpellPowerPercent, WeaponSpecialEffectType.BonusSpellPowerPercent);

            // 14 Bows (Archer): 5 Common, 4 Rare, 3 Epic, 2 Legendary
            AddFamily(all, WeaponType.Bow, HeroClassType.Archer, "Bows", "Bow",
                new[] { "Cung Gỗ Rừng", "Cung Săn Thỏ", "Nỏ Sắt Thường", "Trường Cung Tre", "Cung Du Mục" },
                new[] { "Cung Gió Xoáy", "Cung Ưng Nhãn", "Nỏ Bạc Sắc Bén", "Cung Rừng Sâu" },
                new[] { "Liên Cung Bóng Đêm", "Cung Bão Tố", "Thần Nỏ Xuyên Giáp" },
                new[] { "Thiên Cung Ánh Sáng", "Huyền Cung Sát Thần" },
                WeaponSpecialEffectType.BonusCritDamagePercent, WeaponSpecialEffectType.ExecuteLowHpPercent);

            // 14 Shields (Paladin): 5 Common, 4 Rare, 3 Epic, 2 Legendary
            AddFamily(all, WeaponType.Shield, HeroClassType.Paladin, "Shields", "Shield",
                new[] { "Khiên Gỗ Tròn", "Khiên Sắt Mòn", "Tấm Chắn Lính Gác", "Khiên Đồng Cũ", "Khiên Vuông Thép" },
                new[] { "Khiên Thánh Giá", "Khiên Lam Ngọc", "Tấm Chắn Kỵ Sĩ", "Khiên Phản Quang" },
                new[] { "Đại Khiên Hoàng Kim", "Khiên Aegis Cổ", "Thánh Khiên Hộ Mệnh" },
                new[] { "Thần Khiên Bất Hoại", "Khiên Chấn Động Thiên Đường" },
                WeaponSpecialEffectType.BonusDamageReductionPercent, WeaponSpecialEffectType.ThornsFlatDamage);

            return all;
        }

        private static void AddFamily(
            List<WeaponConfig> output,
            WeaponType weaponType,
            HeroClassType requiredClass,
            string folderName,
            string spriteKey,
            string[] commons,
            string[] rares,
            string[] epics,
            string[] legendaries,
            WeaponSpecialEffectType primaryEffect,
            WeaponSpecialEffectType secondaryEffect)
        {
            CreateTier(output, weaponType, requiredClass, folderName, spriteKey, ItemRarity.Common, commons, 0, WeaponSpecialEffectType.None);
            CreateTier(output, weaponType, requiredClass, folderName, spriteKey, ItemRarity.Rare, rares, 1, primaryEffect);
            CreateTier(output, weaponType, requiredClass, folderName, spriteKey, ItemRarity.Epic, epics, 2, secondaryEffect);
            CreateTier(output, weaponType, requiredClass, folderName, spriteKey, ItemRarity.Legendary, legendaries, 3, primaryEffect);
        }

        private static void CreateTier(
            List<WeaponConfig> output,
            WeaponType weaponType,
            HeroClassType requiredClass,
            string folderName,
            string spriteKey,
            ItemRarity rarity,
            string[] names,
            int tier,
            WeaponSpecialEffectType effect)
        {
            Sprite icon = LoadSprite($"{SpriteRoot}/Weapons/Weapon_{spriteKey}_{rarity}.png");
            for (int i = 0; i < names.Length; i++)
            {
                string id = $"{spriteKey.ToLowerInvariant()}_{rarity.ToString().ToLowerInvariant()}_{i + 1}";
                var w = LoadOrCreate<WeaponConfig>($"{ConfigRoot}/Weapons/{folderName}/{id}.asset");
                w.WeaponId = id;
                w.DisplayName = names[i];
                w.WeaponType = weaponType;
                w.RequiredClass = requiredClass;
                w.Rarity = rarity;
                w.Icon = icon;

                // Balanced scaling across all 4 weapon families (flat win-rate curve from Naked -> Common -> Rare -> Epic -> Legendary!)
                w.HpBonus = weaponType switch
                {
                    WeaponType.Staff  => 14 + tier * 12 + i * 2,
                    WeaponType.Shield => 6 + tier * 9 + i * 2,
                    WeaponType.Bow    => 6 + tier * 10 + i * 2,
                    _                 => 8 + tier * 10 + i * 2
                };
                w.AttackBonus = (weaponType == WeaponType.Shield ? 2 : (weaponType == WeaponType.Staff ? (tier == 0 ? 8 : 7) : 5)) + tier * 4 + (i % 3);
                w.DefenseBonus = weaponType switch
                {
                    WeaponType.Shield => 2 + Mathf.RoundToInt(tier * 2.5f) + (i % 2),  // +2..10 DEF
                    WeaponType.Sword  => 1 + tier * 2 + (i % 2),                        // +1..8 DEF
                    WeaponType.Staff  => 3 + tier * 1 + (i % 2),                        // +3..7 DEF
                    _                 => 1 + tier * 1 + (i % 2)                         // +1..5 DEF
                };
                w.ManaBonus = weaponType == WeaponType.Staff ? (16 + tier * 16 + i * 3) : 0;
                w.CritChanceBonus = weaponType == WeaponType.Bow ? (0.03f + tier * 0.035f) : (tier * 0.02f);

                w.SpecialEffect = effect;
                w.SpecialValue = effect switch
                {
                    WeaponSpecialEffectType.None => 0f,
                    WeaponSpecialEffectType.BonusLifestealPercent => 4f + tier * 2.5f,
                    WeaponSpecialEffectType.BonusSpellPowerPercent => 13f + tier * 7.5f,
                    WeaponSpecialEffectType.BonusCritDamagePercent => 8f + tier * 5.5f,
                    WeaponSpecialEffectType.BonusDamageReductionPercent => 3f + tier * 2f,
                    WeaponSpecialEffectType.ManaRegenPerTurn => 3f + tier * 3f,
                    WeaponSpecialEffectType.ExecuteLowHpPercent => 8f + tier * 5f,
                    WeaponSpecialEffectType.ThornsFlatDamage => 4f + tier * 1.5f,
                    _ => 5f + tier * 4f
                };

                w.Description = $"{names[i]} ({rarity}) cho {requiredClass}. Sai class chỉ nhận +{w.HpBonus} HP.";
                w.CustomBuyPrice = 0; // Uses EconomyConfig rarity price by default

                EditorUtility.SetDirty(w);
                output.Add(w);
            }
        }

        private static List<ConsumableConfig> BuildConsumables()
        {
            EnsureNewShopItemIcons();
            var list = new List<ConsumableConfig>(4);

            var heal = LoadOrCreate<ConsumableConfig>($"{ConfigRoot}/Items/Item_HealPotion.asset");
            heal.ItemId = "heal_potion";
            heal.DisplayName = "Bình Hồi Máu";
            heal.Description = "+35 HP tối đa & máu đầu hiệp sau";
            heal.Type = ConsumableType.HealPotion;
            heal.EffectValue = 35f;
            heal.Price = 5;
            heal.Icon = LoadSprite($"{SpriteRoot}/Items/Item_HealPotion.png");
            EditorUtility.SetDirty(heal);
            list.Add(heal);

            var dmg = LoadOrCreate<ConsumableConfig>($"{ConfigRoot}/Items/Item_DamageElixir.asset");
            dmg.ItemId = "damage_elixir";
            dmg.DisplayName = "Thuốc Tăng Dame";
            dmg.Description = "+20% sát thương trong 1 hiệp sau";
            dmg.Type = ConsumableType.NextRoundDamageBuff;
            dmg.EffectValue = 0.20f;
            dmg.Price = 6;
            dmg.Icon = LoadSprite($"{SpriteRoot}/Items/Item_DamageElixir.png");
            EditorUtility.SetDirty(dmg);
            list.Add(dmg);

            var block = LoadOrCreate<ConsumableConfig>($"{ConfigRoot}/Items/Item_BlockCharm.asset");
            block.ItemId = "block_charm";
            block.DisplayName = "Bùa Hộ Mệnh";
            block.Description = "Đỡ trọn 1 đòn đầu tiên ở hiệp sau";
            block.Type = ConsumableType.NextRoundBlockFirstHit;
            block.EffectValue = 1f;
            block.Price = 6;
            block.Icon = LoadSprite($"{SpriteRoot}/Items/Item_BlockCharm.png");
            EditorUtility.SetDirty(block);
            list.Add(block);

            var eco = LoadOrCreate<ConsumableConfig>($"{ConfigRoot}/Items/Item_EcoPouch.asset");
            eco.ItemId = "eco_pouch";
            eco.DisplayName = "Túi Đầu Tư";
            eco.Description = "Nhận +7 Coin vào lượt chợ sau (lãi +3C)";
            eco.Type = ConsumableType.EcoCoinBonus;
            eco.EffectValue = 7f;
            eco.Price = 4;
            eco.Icon = LoadSprite($"{SpriteRoot}/Items/Item_EcoPouch.png");
            EditorUtility.SetDirty(eco);
            list.Add(eco);

            return list;
        }

        private static void EnsureNewShopItemIcons()
        {
            string itemsDir = $"{SpriteRoot}/Items";
            string blockPath = $"{itemsDir}/Item_BlockCharm.png";
            string ecoPath = $"{itemsDir}/Item_EcoPouch.png";
            bool createdAny = false;

            if (!System.IO.File.Exists(blockPath))
            {
                // 16x16 Glowing Aegis Rune Charm (cyan-gold dark fantasy ward)
                var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
                var clear = new Color(0, 0, 0, 0);
                var border = new Color(0.18f, 0.12f, 0.24f, 1f);
                var gold = new Color(0.95f, 0.78f, 0.30f, 1f);
                var cyan = new Color(0.36f, 0.88f, 0.92f, 1f);
                var core = new Color(0.84f, 0.98f, 1.00f, 1f);
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    int dx = Mathf.Abs(x - 7);
                    int dy = y - 8;
                    bool inShield = (y >= 3 && y <= 13) && (dx <= (y >= 7 ? 5 : Mathf.Max(1, y - 2)));
                    bool edge = inShield && (y == 13 || dx == (y >= 7 ? 5 : Mathf.Max(1, y - 2)) || y == 3);
                    bool rune = inShield && (dx == 0 && y >= 5 && y <= 11 || dy == 1 && dx <= 2);
                    tex.SetPixel(x, y, !inShield ? clear : (edge ? gold : (rune ? core : cyan)));
                }
                tex.Apply();
                System.IO.File.WriteAllBytes(blockPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                createdAny = true;
            }

            if (!System.IO.File.Exists(ecoPath))
            {
                // 16x16 Dark Fantasy Gold Coin Investment Pouch
                var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
                var clear = new Color(0, 0, 0, 0);
                var leather = new Color(0.48f, 0.28f, 0.14f, 1f);
                var darkLeather = new Color(0.28f, 0.16f, 0.08f, 1f);
                var gold = new Color(0.98f, 0.82f, 0.28f, 1f);
                var shine = new Color(1.00f, 0.95f, 0.72f, 1f);
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    float dx = x - 7.5f;
                    float dy = y - 6.0f;
                    bool body = (dx * dx) / 24f + (dy * dy) / 20f <= 1f;
                    bool neck = y >= 10 && y <= 13 && Mathf.Abs(x - 7.5f) <= (y == 10 ? 2.2f : 3.2f);
                    bool ribbon = y == 10 && Mathf.Abs(x - 7.5f) <= 2.5f;
                    bool coin = (x >= 6 && x <= 9 && y >= 4 && y <= 7) && !((x == 6 || x == 9) && (y == 4 || y == 7));
                    if (coin) tex.SetPixel(x, y, (x == 7 && y == 6) ? shine : gold);
                    else if (ribbon) tex.SetPixel(x, y, gold);
                    else if (body || neck) tex.SetPixel(x, y, (y < 4 || x > 10) ? darkLeather : leather);
                    else tex.SetPixel(x, y, clear);
                }
                tex.Apply();
                System.IO.File.WriteAllBytes(ecoPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                createdAny = true;
            }

            if (createdAny)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                PixelAssetImporterTool.ConfigureSprites();
            }
        }

        private static List<AIPersonalityConfig> BuildPersonalities()
        {
            var list = new List<AIPersonalityConfig>(4);

            // 0: Vui tính, hòa đồng
            var bip = LoadOrCreate<AIPersonalityConfig>($"{ConfigRoot}/AI/Personalities/AI_0_Bip.asset");
            bip.AiId = 0; bip.DisplayName = "Bíp"; bip.ArchetypeLabel = "Vui tính · Hòa đồng";
            bip.PersonalityType = AIPersonalityType.CheerfulSocial;
            bip.AvatarSprite = LoadSprite($"{SpriteRoot}/Avatars/Avatar_Bip.png");
            bip.ThemeColor = new Color(0.38f, 0.90f, 0.72f);
            bip.VoicePitch = 1.15f;
            bip.InitialCivilityMask = 0.96f; bip.MaskDecaySpeed = 0.08f;
            bip.Stubbornness = 0.22f; bip.Greediness = 0.25f; bip.Aggressiveness = 0.35f;
            bip.DeceptionTendency = 0.18f; bip.PrivateChatTendency = 0.35f;
            bip.RecallMessageTendency = 0.20f; bip.DeleteMessageTendency = 0.08f;
            bip.SilenceOnGoodLootTendency = 0.20f; bip.VCoinSpendWillingness = 0.55f;
            bip.PreferredClasses = new[] { HeroClassType.Paladin, HeroClassType.Archer, HeroClassType.Mage, HeroClassType.Warrior };
            EditorUtility.SetDirty(bip);
            list.Add(bip);

            // 1: Nóng nảy, bốc đồng
            var coc = LoadOrCreate<AIPersonalityConfig>($"{ConfigRoot}/AI/Personalities/AI_1_Coc.asset");
            coc.AiId = 1; coc.DisplayName = "Cọc"; coc.ArchetypeLabel = "Nóng nảy · Bốc đồng";
            coc.PersonalityType = AIPersonalityType.HotHeadedImpulsive;
            coc.AvatarSprite = LoadSprite($"{SpriteRoot}/Avatars/Avatar_Coc.png");
            coc.ThemeColor = new Color(1.0f, 0.38f, 0.34f);
            coc.VoicePitch = 0.85f;
            coc.InitialCivilityMask = 0.84f; coc.MaskDecaySpeed = 0.18f;
            coc.Stubbornness = 0.74f; coc.Greediness = 0.45f; coc.Aggressiveness = 0.92f;
            coc.DeceptionTendency = 0.30f; coc.PrivateChatTendency = 0.28f;
            coc.RecallMessageTendency = 0.62f; coc.DeleteMessageTendency = 0.22f;
            coc.SilenceOnGoodLootTendency = 0.15f; coc.VCoinSpendWillingness = 0.80f;
            coc.PreferredClasses = new[] { HeroClassType.Warrior, HeroClassType.Archer, HeroClassType.Mage, HeroClassType.Paladin };
            EditorUtility.SetDirty(coc);
            list.Add(coc);

            // 2: Tự tin, mưu mô
            var muu = LoadOrCreate<AIPersonalityConfig>($"{ConfigRoot}/AI/Personalities/AI_2_Muu.asset");
            muu.AiId = 2; muu.DisplayName = "Mưu"; muu.ArchetypeLabel = "Tự tin · Mưu mô";
            muu.PersonalityType = AIPersonalityType.ConfidentSchemer;
            muu.AvatarSprite = LoadSprite($"{SpriteRoot}/Avatars/Avatar_Muu.png");
            muu.ThemeColor = new Color(0.76f, 0.50f, 1.0f);
            muu.VoicePitch = 1.0f;
            muu.InitialCivilityMask = 0.94f; muu.MaskDecaySpeed = 0.14f;
            muu.Stubbornness = 0.55f; muu.Greediness = 0.62f; muu.Aggressiveness = 0.60f;
            muu.DeceptionTendency = 0.86f; muu.PrivateChatTendency = 0.85f;
            muu.RecallMessageTendency = 0.22f; muu.DeleteMessageTendency = 0.55f;
            muu.SilenceOnGoodLootTendency = 0.72f; muu.VCoinSpendWillingness = 0.65f;
            muu.PreferredClasses = new[] { HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin, HeroClassType.Warrior };
            EditorUtility.SetDirty(muu);
            list.Add(muu);

            // 3: Tham lam, cứng đầu
            var keo = LoadOrCreate<AIPersonalityConfig>($"{ConfigRoot}/AI/Personalities/AI_3_Keo.asset");
            keo.AiId = 3; keo.DisplayName = "Keo"; keo.ArchetypeLabel = "Tham lam · Cứng đầu";
            keo.PersonalityType = AIPersonalityType.GreedyStubborn;
            keo.AvatarSprite = LoadSprite($"{SpriteRoot}/Avatars/Avatar_Keo.png");
            keo.ThemeColor = new Color(1.0f, 0.82f, 0.28f);
            keo.VoicePitch = 0.94f;
            keo.InitialCivilityMask = 0.88f; keo.MaskDecaySpeed = 0.15f;
            keo.Stubbornness = 0.92f; keo.Greediness = 0.95f; keo.Aggressiveness = 0.52f;
            keo.DeceptionTendency = 0.68f; keo.PrivateChatTendency = 0.55f;
            keo.RecallMessageTendency = 0.25f; keo.DeleteMessageTendency = 0.25f;
            keo.SilenceOnGoodLootTendency = 0.90f; keo.VCoinSpendWillingness = 0.20f;
            keo.PreferredClasses = new[] { HeroClassType.Archer, HeroClassType.Warrior, HeroClassType.Paladin, HeroClassType.Mage };
            EditorUtility.SetDirty(keo);
            list.Add(keo);

            return list;
        }

        private static AudioLibraryConfig BuildAudioLibrary()
        {
            var lib = LoadOrCreate<AudioLibraryConfig>($"{ConfigRoot}/Audio/AudioLibraryConfig.asset");
            lib.BgmIdleLobby = LoadClip($"{AudioRoot}/BGM/BGM_IdleLobby.wav");
            lib.BgmCombatLoop = LoadClip($"{AudioRoot}/BGM/BGM_CombatLoop.wav");
            lib.AiVoiceBlips = new[]
            {
                LoadClip($"{AudioRoot}/SFX/VoiceBlips/Voice_Bip.wav"),
                LoadClip($"{AudioRoot}/SFX/VoiceBlips/Voice_Coc.wav"),
                LoadClip($"{AudioRoot}/SFX/VoiceBlips/Voice_Muu.wav"),
                LoadClip($"{AudioRoot}/SFX/VoiceBlips/Voice_Keo.wav")
            };
            lib.SfxSlash = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Slash.wav");
            lib.SfxBerserk = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Berserk.wav");
            lib.SfxArrowMulti = LoadClip($"{AudioRoot}/SFX/Combat/SFX_ArrowMulti.wav");
            lib.SfxArrowSnipe = LoadClip($"{AudioRoot}/SFX/Combat/SFX_ArrowSnipe.wav");
            lib.SfxFire = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Fire.wav");
            lib.SfxWater = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Water.wav");
            lib.SfxLightning = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Lightning.wav");
            lib.SfxComboNova = LoadClip($"{AudioRoot}/SFX/Combat/SFX_ComboNova.wav");
            lib.SfxShieldUp = LoadClip($"{AudioRoot}/SFX/Combat/SFX_ShieldUp.wav");
            lib.SfxShieldDetonate = LoadClip($"{AudioRoot}/SFX/Combat/SFX_ShieldDetonate.wav");
            lib.SfxHeal = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Heal.wav");
            lib.SfxHit = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Hit.wav");
            lib.SfxCrit = LoadClip($"{AudioRoot}/SFX/Combat/SFX_Crit.wav");
            lib.SfxUiClick = LoadClip($"{AudioRoot}/SFX/UI/SFX_UiClick.wav");
            lib.SfxTabSwitch = LoadClip($"{AudioRoot}/SFX/UI/SFX_TabSwitch.wav");
            lib.SfxChatNotify = LoadClip($"{AudioRoot}/SFX/UI/SFX_ChatNotify.wav");
            lib.SfxMessageRecall = LoadClip($"{AudioRoot}/SFX/UI/SFX_MsgRecall.wav");
            lib.SfxShopBuy = LoadClip($"{AudioRoot}/SFX/UI/SFX_ShopBuy.wav");
            lib.SfxTradeAccept = LoadClip($"{AudioRoot}/SFX/UI/SFX_TradeAccept.wav");
            lib.SfxTradeReject = LoadClip($"{AudioRoot}/SFX/UI/SFX_TradeReject.wav");
            lib.SfxDiceRoll = LoadClip($"{AudioRoot}/SFX/Events/SFX_DiceRoll.wav");
            lib.SfxLegendaryDrop = LoadClip($"{AudioRoot}/SFX/Events/SFX_LegendaryDrop.wav");
            lib.SfxPhaseHorn = LoadClip($"{AudioRoot}/SFX/Events/SFX_PhaseHorn.wav");
            lib.SfxSectionVictory = LoadClip($"{AudioRoot}/SFX/Events/SFX_SectionVictory.wav");

            EditorUtility.SetDirty(lib);
            return lib;
        }

        private static DialogueBankSO BuildVietnameseDialogueBank()
        {
            var bank = LoadOrCreate<DialogueBankSO>($"{ConfigRoot}/AI/Dialogues/DialogueBank_VN.asset");
            bank.Groups.Clear();

            // Helper to populate Masked (early polite) vs Revealed (true self) lines per personality
            void Add(AIPersonalityType p, ChatIntentType intent, bool masked, params string[] lines)
            {
                bank.Groups.Add(new DialogueTemplateGroup
                {
                    Personality = p,
                    Intent = intent,
                    IsMaskedPolite = masked,
                    Lines = new List<string>(lines)
                });
            }

            // ---- CHEERFUL SOCIAL (Bíp) ----
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.DraftClaim, true,
                "Hế lô cả nhà! Mình chọn {class} cho vui vẻ nhé~",
                "Chào mọi người! Ván này cho mình thử {class} nha!",
                "Mình xin slot {class} trước nha cả phòng ơi!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.DraftClaim, false,
                "Cười lên nào, mình lại ôm {class} đi gõ đầu từng bạn đây!",
                "{class} của mình nhé, đụng vô là mình hết hiền đâu haha!",
                "Ván này mình giữ {class}, nhớ nương tay chút nha~");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.DraftPersuade, true,
                "{target} ơi nhường mình {class} đi, ván sau mình đổi đồ đẹp cho!",
                "Đừng trùng tướng tội nghiệp cả hai {target} ơi, đổi con khác nhé~",
                "Thôi mà {target}, nhường mình {class} lần này đi rồi mình trả lễ!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.DraftThreaten, false,
                "Mình hiền chứ không dễ bắt nạt đâu {target}, {class} này mình không nhả!",
                "Đừng ép mình phải căng nhé {target}, mình giữ cứng {class} đấy!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.DraftYield, true,
                "Hì thôi để mình sang {class} cho cả phòng hòa thuận nha!",
                "Ok ok mình nhường liền, sang {class} chơi cũng vui!",
                "Thôi dĩ hòa vi quý, mình chuyển sang {class} vậy~");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.TradeOffer, true,
                "{target} ơi mình nhặt được {weapon} ({rarity}), bạn có muốn đổi không?",
                "Trao đổi hữu nghị nhé {target}, mình đưa {weapon} ({rarity}) nè!",
                "{target} xem thử cây {weapon} ({rarity}) này đi, hợp với bạn lắm đó!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.TradeDeceive, false,
                "Thề luôn {target}, cây {weapon} này chuẩn {claimedRarity} cực xịn, tin bạn thân đi!",
                "Chỉ riêng {target} mới để giá hời cây {weapon} ({claimedRarity}) này đó!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.TradeAccept, true,
                "Chốt đơn liền {target}! Hợp tác vui vẻ nhé~",
                "Ok luôn {target}, đổi thế này cả hai cùng có lợi!",
                "Cảm ơn {target} nha, để mình đeo thử ngay!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.TradeReject, true,
                "Ui tiếc quá {target} ơi, kèo này mình hơi thiệt nên thôi nha~",
                "Hẹn {target} hiệp sau nhé, món này mình cần giữ lại mất rồi!",
                "Xin lỗi {target} nha, lần này mình chưa đổi được đâu!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.TradeInsult, false,
                "Ơ kìa {target}, bạn định gài mình đấy à? Hết vui rồi nha!",
                "Tưởng mình dễ tin người nên đưa kèo bẫy hả {target}? Không có cửa đâu!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.CombatTaunt, true,
                "Ái chà xin lỗi {target} trước nha, đòn này hơi đau xíu!",
                "Chơi vui là chính nha {target} ơi, nhận chiêu nè~",
                "Cho mình xin nhẹ chút máu nha {target}!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.CombatTaunt, false,
                "Cười nhẹ một cái rồi tiễn {target} lên bảng đếm số nha!",
                "Ngỡ mình hiền dễ bắt nạt hả {target}? Ăn đòn đi!",
                "Đừng trách mình nha {target}, tới lượt mình trả lễ rồi!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.CombatPanic, false,
                "Ối giời ơi sao ai cũng nhắm mình thế này?! Cứu với!",
                "Bình tĩnh mấy bạn ơi, máu mình mỏng dính rồi đừng dồn nữa!",
                "Hu hu đau quá đi mất, tha cho mình một lượt đi mà!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.CombatAlliance, true,
                "Này mọi người ơi, {target} sắp thắng tới {wins} hiệp rồi, mình hợp sức cản lại đi!",
                "Đừng đánh nhau vội, dồn lực chặn {target} trước kẻo hết cơ hội đó!");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.VictoryBoast, false,
                "Hihi +{vcoin} VCoin vào ví! Ai bảo hòa đồng là không biết lật kèo nào~",
                "Tuyệt vời ông mặt trời! +{vcoin} VCoin gọn ghẽ, cảm ơn cả phòng nhé!",
                "Chơi vui mà vẫn đứng nhất! +{vcoin} VCoin bỏ túi nè~");
            Add(AIPersonalityType.CheerfulSocial, ChatIntentType.DefeatSalty, true,
                "Chúc mừng {target} nha, vòng sau tới lượt mình lật kèo đó~",
                "Ái chà {target} đánh hay quá, vòng sau mình không nhường nữa đâu!",
                "Xém chút nữa là mình ăn rồi! Vòng tới nhớ coi chừng mình nha {target}!");

            // ---- HOT-HEADED IMPULSIVE (Cọc) ----
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.DraftClaim, true,
                "Tôi lấy {class} nhé, hy vọng không ai chọn trùng.",
                "Ván này tôi đi {class}, mọi người chọn con khác đi.",
                "Tôi chốt {class} trước, đừng để mất thời gian.");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.DraftClaim, false,
                "Tránh hết ra! {class} là của tôi, đứa nào giành tôi khô máu luôn!",
                "Khóa cứng {class}! Thách đứa nào dám trùng!",
                "Tôi ôm {class} rồi đấy, thích thì vào mà tranh!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.DraftPersuade, true,
                "Này {target}, đổi sang con khác đi cho đỡ phiền cả hai!",
                "{target}, tôi đang nóng máu muốn đánh {class}, bạn nhường chút đi!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.DraftThreaten, false,
                "Này {target}, nhả {class} ra ngay! Không thì cả hai cùng nghỉ Hiệp 1 luôn!",
                "Lì thế {target}?! Tôi thà bị loại chứ không đổi đâu đấy!",
                "Đừng thử độ lì của tôi {target}! Đổi tướng ngay trước khi hết giờ!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.DraftYield, false,
                "Bực mình thật! Thôi tôi sang {class}, vào trận tôi gõ bạn đầu tiên {target}!",
                "Nhường đấy {target}, đừng tưởng thắng! Sang {class} tôi vẫn đấm nát sân!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.TradeOffer, false,
                "Này {target}, cầm {weapon} ({rarity}) rồi đưa đồ của bạn đây, nhanh gọn!",
                "{target}, đổi {weapon} ({rarity}) không? Đừng có lề mề!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.TradeDeceive, false,
                "Tin tôi đi {target}, cây {weapon} này chuẩn {claimedRarity} xịn đét, đổi lẹ!",
                "Hàng {claimedRarity} đấy {target}, {weapon} này bỏ lỡ đừng tiếc!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.TradeAccept, false,
                "Được! Đổi lẹ còn vào đập nhau {target}!",
                "Chốt kèo {target}! Mong là đồ dùng ra hồn đấy!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.TradeReject, false,
                "Kèo chán ốm {target}! Giữ lại tự dùng cho khỏe!",
                "Không đổi gì hết {target}, mất thời gian quá đi!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.TradeInsult, false,
                "Đồ rác thế kia mà cũng vác mặt sang gạ đổi à {target}?! Biến ngay!",
                "Định úp bô tôi hả {target}? Tưởng tôi dễ lừa lắm sao?!",
                "Láo thật {target}, đưa kèo lừa đảo ra trước mặt tôi à?!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.CombatTaunt, false,
                "Đứng yên đó {target}! Tôi băm nát bạn ngay lượt này!",
                "Nãy dám cà khịa tôi hả {target}? Ăn trọn dame đi!",
                "Tới số rồi {target}! Đỡ nổi cú này không?!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.CombatPanic, false,
                "Khoan!! Sao cả đám quay sang đấm mỗi tôi thế này?!",
                "Đau vãi chưởng! Đừng dồn tôi nữa mấy ông nội!",
                "Chơi hội đồng à?! Có ngon thì ra đấu tay đôi xem nào!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.CombatAlliance, false,
                "Này, {target} sắp ăn {wins} hiệp rồi! Đập nó trước xong tôi với bạn tính sau!",
                "Khoan đánh tôi, quay sang băm {target} trước kẻo nó thắng trắng bây giờ!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.VictoryBoast, false,
                "Haha thấy sức mạnh chưa?! +{vcoin} VCoin xứng đáng về tay kẻ mạnh nhất!",
                "Đè bẹp cả phòng! +{vcoin} VCoin vào túi, đứa nào phục chưa?!",
                "Khô máu là chân ái! +{vcoin} VCoin gọn lẹ, vòng sau tôi lại càn quét!");
            Add(AIPersonalityType.HotHeadedImpulsive, ChatIntentType.DefeatSalty, false,
                "Game nhân phẩm rác rưởi! Vòng sau tôi đấm bay màu {target}!",
                "Rùa thôi {target} ơi! Vòng tới đừng hòng sống sót!",
                "Cay thật! Vừa mới đen tay một chút mà {target} đã ăn may rồi!");

            // ---- CONFIDENT SCHEMER (Mưu) ----
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.DraftClaim, true,
                "Tôi nghĩ {class} khá hợp chiến thuật ván này, xin phép chọn trước nhé.",
                "Mọi người cứ thoải mái, tôi lấy {class} thôi.",
                "{class} là quân cờ hợp lý nhất lúc này, tôi chọn trước nhé.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.DraftClaim, false,
                "Tính toán xong hết rồi, {class} sẽ kiểm soát hoàn toàn ván này.",
                "Tôi lấy {class}. Khuyên thật lòng là đừng ai cản đường.",
                "Đã chốt {class}, mọi kịch bản khác đều bất lợi cho các bạn.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.DraftPersuade, true,
                "Xét tỷ lệ thắng thì {target} sang tướng khác sẽ có lợi hơn đấy, để {class} cho tôi.",
                "{target}, cố tranh {class} chỉ làm người thứ ba hưởng lợi thôi.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.DraftThreaten, false,
                "{target}, nếu bạn thích nghỉ Hiệp 1 cùng tôi thì cứ giữ {class}. Tôi không nao núng đâu.",
                "Đừng đấu tâm lý với tôi {target}, tôi biết bạn không dám đánh đổi Hiệp 1.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.DraftYield, false,
                "Thú vị đấy {target}. Tôi đổi sang {class} — nhưng nước đi này sẽ khiến bạn hối hận.",
                "Lùi một bước để tính đường dài. Sang {class} càng dễ đọc bài của {target}.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.TradeOffer, true,
                "{target}, cây {weapon} ({rarity}) này khớp hoàn hảo với đội hình của bạn, đổi nhé?",
                "Kèo đôi bên cùng có lợi cho {target}: {weapon} ({rarity}) đổi lấy món bạn đang dư.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.TradeDeceive, false,
                "Suỵt {target}, tôi có {weapon} bậc {claimedRarity} xịn lắm, đổi kín với tôi kẻo mấy đứa kia biết!",
                "Cơ hội hiếm đó {target}, {weapon} ({claimedRarity}) này mạnh hơn đồ bạn nhiều, chốt nhanh đi.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.TradeAccept, true,
                "Tính ra kèo này ổn. Chốt với {target}.",
                "Hợp lý đấy {target}, tôi đồng ý trao đổi.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.TradeReject, false,
                "Kèo này lợi nghiêng hẳn về phía {target}. Tôi từ chối.",
                "Tính toán sơ qua là thấy lỗ rồi {target}, để dịp khác nhé.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.TradeInsult, false,
                "Mánh khóe non tay quá {target}, đừng cố qua mặt tôi nữa.",
                "Tôi đọc vị được cái bẫy của {target} từ đầu rồi. Thật đáng thất vọng.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.CombatTaunt, false,
                "Nước đi của {target} nằm gọn trong dự đoán của tôi rồi.",
                "Đã tới lúc loại mắt xích nguy hiểm nhất — xin lỗi nhé {target}.",
                "Mọi sai lầm đều phải trả giá, {target} ạ.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.CombatPanic, false,
                "Tình thế hơi lệch khỏi dự tính… nhưng tôi vẫn còn đường lật cờ.",
                "Dồn sát thương nhanh thật đấy, xem ra tôi đánh giá thấp các bạn rồi.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.CombatAlliance, false,
                "Nghe này, {target} đã dẫn {wins} hiệp rồi — liên minh hạ hắn trước xong ta tính tiếp!",
                "Đừng mắc bẫy chia rẽ, dồn sát thương chặn {target} trước, tôi không đánh bạn lượt này đâu.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.VictoryBoast, false,
                "Mọi nước đi đều nằm trong tính toán. +{vcoin} VCoin quá dễ dàng.",
                "Các bạn còn phải học dài mới đoán được bài của tôi. +{vcoin} VCoin!",
                "Một ván cờ hoàn hảo. +{vcoin} VCoin là phần thưởng tất yếu.");
            Add(AIPersonalityType.ConfidentSchemer, ChatIntentType.DefeatSalty, false,
                "Thú vị đấy {target}… lần này tôi sót một biến số, vòng sau sẽ không tái diễn.",
                "Ghi nhận nước đi của {target}. Dữ liệu vòng này đủ để tôi khóa chặt bạn ở vòng tới.",
                "Thua một vòng không nói lên điều gì, {target} cứ tận hưởng nốt đi.");

            // ---- GREEDY STUBBORN (Keo) ----
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.DraftClaim, true,
                "Tôi chọn {class} trước rồi nha, xin đừng đổi trùng.",
                "Cho tôi giữ {class} nhé, tôi quen tay con này.",
                "Tôi đặt gạch {class}, ai tới sau tự chọn con khác đi.");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.DraftClaim, false,
                "{class} của tôi, miễn thương lượng!",
                "Đừng phí nước bọt, tôi ôm cứng {class} tới cuối giờ!",
                "Khỏi bàn cãi, {class} là suất của tôi ván này!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.DraftPersuade, true,
                "{target} đổi con khác đi, mất Hiệp 1 là mất tiền thưởng đấy!",
                "Tính kinh tế đi {target}, tranh {class} cả hai đều tay trắng 0 Coin!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.DraftThreaten, false,
                "Cứ việc chọn trùng đi {target}, tôi lì hơn bạn tưởng nhiều!",
                "Không đổi là không đổi, mất Hiệp 1 cũng mặc kệ!",
                "Đừng hòng dọa tôi nhả {class} ra nhé {target}!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.DraftYield, false,
                "Hừ, tiếc mấy đồng Coin Hiệp 1 nên tôi mới sang {class} đấy nhé {target}!",
                "Tính ra nghỉ Hiệp 1 lỗ quá, thôi tôi sang {class} cho chắc ăn.");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.TradeOffer, false,
                "{target}, muốn lấy {weapon} ({rarity}) thì bỏ thêm Coin ra đây, không có chuyện đổi ngang!",
                "Đồ của tôi đáng giá lắm nhé {target}, chịu chi thì nói chuyện tiếp.",
                "Hàng chuẩn giá hời đây {target}: {weapon} ({rarity}), chốt nhanh kẻo tôi tăng giá!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.TradeDeceive, false,
                "Hàng {claimedRarity} hiếm có khó tìm đấy {target}, {weapon} này tôi để hữu nghị lắm rồi!",
                "Đừng trả giá nữa {target}, {weapon} chuẩn {claimedRarity}, mua hời đấy!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.TradeAccept, false,
                "Tính ra có lãi nhẹ, được rồi chốt với {target}!",
                "Kèo này coi như không lỗ, tôi đồng ý {target}.");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.TradeReject, false,
                "Lỗ to! Không bao giờ tôi nhả món này cho {target}!",
                "Mơ đi {target}, giữ trong túi bán lấy lợi còn hơn đổi cho bạn!",
                "Giá bèo thế mà đòi đổi à {target}? Cất ví lại đi!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.TradeInsult, false,
                "Định chém đẹp tôi à {target}? Tôi tính từng đồng một chứ đâu có ngốc!",
                "Đồ dỏm đòi đổi đồ xịn, {target} nghĩ tôi không biết giá thị trường sao?!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.CombatTaunt, false,
                "Đừng làm xước giáp mới mua của tôi nhé {target}!",
                "Gục nhanh đi {target} để tôi còn gom tiền thưởng cuối hiệp!",
                "Mỗi cú đánh đều tính ra tiền cả đấy {target}!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.CombatPanic, false,
                "Khoan đã! Tôi vừa đầu tư bao nhiêu Coin vào bộ đồ này đấy!",
                "Đừng đánh tôi nữa, chết sớm là lỗ vốn nặng luôn đấy!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.CombatAlliance, false,
                "Hiệp này để {target} ăn {wins} điểm là lỗ cả làng, hợp lực dọn nó trước đi!",
                "Bắt tay tạm hạ {target} trước, tiền thưởng ai nấy giữ!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.VictoryBoast, false,
                "+{vcoin} VCoin nữa vào két sắt! Chẳng dại gì tiêu hoang đâu hehe!",
                "Đầu tư chuẩn bài, lời đậm +{vcoin} VCoin! Quá đã!",
                "Cất gọn +{vcoin} VCoin vào kho, vòng sau lại tích tiếp!");
            Add(AIPersonalityType.GreedyStubborn, ChatIntentType.DefeatSalty, false,
                "Uổng công tích đồ cả vòng mà để {target} hốt mất +{vcoin} VCoin!",
                "Lỗ vốn nặng với {target} rồi… vòng sau tôi phải đòi lại cả gốc lẫn lãi!",
                "Tiếc đứt ruột mấy đồng Coin! Vòng tới tôi ôm chặt lợi thế không nhả cho {target} đâu!");

            EditorUtility.SetDirty(bank);
            return bank;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;

            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);
        private static AudioClip LoadClip(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }
}
