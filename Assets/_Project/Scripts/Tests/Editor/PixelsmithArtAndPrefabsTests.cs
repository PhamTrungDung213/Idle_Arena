using AIArena.Data;
using AIArena.Editor;
using AIArena.Visuals;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AIArena.Tests.Editor
{
    public sealed class PixelsmithArtAndPrefabsTests
    {
        private static readonly string[] HeroNames = { "Warrior", "Mage", "Archer", "Paladin" };

        [Test]
        public void FourStandaloneHeroPrefabs_ExistInAssets_WithFullPixelsmithAnimations()
        {
            foreach (string heroName in HeroNames)
            {
                string path = $"{PixelsmithAssetPipeline.HeroPrefabDir}/Hero_{heroName}.prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Missing hero prefab: {path}");

                var sr = prefab.GetComponent<SpriteRenderer>();
                var anim = prefab.GetComponent<PixelsmithSpriteAnimator>();
                var ctrl = prefab.GetComponent<HeroVisualController>();
                var badge = prefab.GetComponentInChildren<UnderFootSkillBadgeView>(true);

                Assert.IsNotNull(sr, $"{path} missing SpriteRenderer");
                Assert.IsNotNull(sr.sprite, $"{path} SpriteRenderer missing default Idle sprite");
                Assert.IsNotNull(anim, $"{path} missing PixelsmithSpriteAnimator");
                Assert.IsNotNull(anim.AnimationSet, $"{path} missing HeroAnimationSetSO");
                Assert.IsNotNull(ctrl, $"{path} missing HeroVisualController");
                Assert.IsNotNull(badge, $"{path} missing UnderFootSkillBadgeView");

                HeroAnimationSetSO set = anim.AnimationSet;
                Assert.IsNotNull(set.PortraitSprite, $"{heroName} missing 128x128 PortraitSprite");
                AssertClipValid(set.Idle, $"{heroName}_Idle", expectedMinFrames: 6, expectLoop: true, expectedEvent: null);
                AssertClipValid(set.Attack, $"{heroName}_Attack", expectedMinFrames: 6, expectLoop: false, expectedEvent: "hit");
                AssertClipValid(set.Skill, $"{heroName}_Skill", expectedMinFrames: 6, expectLoop: false, expectedEvent: "hit");
                AssertClipValid(set.Hurt, $"{heroName}_Hurt", expectedMinFrames: 3, expectLoop: false, expectedEvent: null);
                AssertClipValid(set.Death, $"{heroName}_Death", expectedMinFrames: 6, expectLoop: false, expectedEvent: "land");
            }
        }

        [Test]
        public void SkillIconLibrary_ContainsAll16Native128Icons()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            Assert.IsNotNull(db, "GameDatabaseConfig missing");
            Assert.IsNotNull(db.SkillIcons, "SkillIconLibrarySO not wired on GameDatabaseConfig");

            SkillIconLibrarySO lib = db.SkillIcons;
            CombatActionType[] allActions =
            {
                CombatActionType.BasicAttack,
                CombatActionType.WarriorSplitAttack,
                CombatActionType.WarriorShieldBreaker,
                CombatActionType.MageCastFire,
                CombatActionType.MageCastWater,
                CombatActionType.MageCastLightning,
                CombatActionType.MageHealTarget,
                CombatActionType.MageChannelCombo,
                CombatActionType.ArcherMultiShot,
                CombatActionType.ArcherSnipeShot,
                CombatActionType.ArcherMarkedShot,
                CombatActionType.PaladinRaiseShield,
                CombatActionType.PaladinShieldBash,
                CombatActionType.PaladinHealTarget,
            };

            foreach (var action in allActions)
            {
                Sprite s = lib.GetActionIcon(action);
                Assert.IsNotNull(s, $"Missing SkillIcon for {action}");
                Assert.AreEqual(128, (int)s.rect.width, $"SkillIcon {action} width should be 128");
                Assert.AreEqual(128, (int)s.rect.height, $"SkillIcon {action} height should be 128");
            }

            Assert.IsNotNull(lib.GetStatusIcon(StatusEffectIconType.Burn), "Missing Burn status icon");
            Assert.IsNotNull(lib.GetStatusIcon(StatusEffectIconType.ArmorBreak), "Missing ArmorBreak status icon");
            Assert.IsNotNull(lib.GetStatusIcon(StatusEffectIconType.Marked), "Missing Marked status icon");
        }

        [Test]
        public void EnvironmentAndRpgUiSprites_ExistAndUsePointFilter()
        {
            string[] paths =
            {
                $"{PixelsmithAssetPipeline.EnvDir}/Arena_IsoRoom.png",
                $"{PixelsmithAssetPipeline.EnvDir}/Arena_CenterShrine.png",
                $"{PixelsmithAssetPipeline.EnvDir}/Arena_FrontPillar.png",
                $"{PixelsmithAssetPipeline.UiDir}/UI_RpgFrame9Slice.png",
                $"{PixelsmithAssetPipeline.UiDir}/UI_RpgCard9Slice.png",
                $"{PixelsmithAssetPipeline.UiDir}/UI_ScrollRibbon9Slice.png",
                $"{PixelsmithAssetPipeline.UiDir}/UI_SkillSlotFrame.png",
                $"{PixelsmithAssetPipeline.UiDir}/UI_UnderFootPill9Slice.png",
                $"{PixelsmithAssetPipeline.UiDir}/Icon_WingedHeart.png",
            };

            foreach (string p in paths)
            {
                var spr = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                Assert.IsNotNull(spr, $"Missing Pixelsmith sprite: {p}");
                Assert.AreEqual(FilterMode.Point, spr.texture.filterMode, $"Sprite must use Point filter: {p}");
            }
        }

        private static void AssertClipValid(PixelsmithAnimClip clip, string label, int expectedMinFrames, bool expectLoop, string expectedEvent)
        {
            Assert.IsNotNull(clip, $"{label} clip is null");
            Assert.IsTrue(clip.IsValid, $"{label} clip invalid");
            Assert.GreaterOrEqual(clip.Frames.Length, expectedMinFrames, $"{label} expected >= {expectedMinFrames} frames");
            Assert.AreEqual(expectLoop, clip.Loop, $"{label} loop mismatch");
            Assert.Greater(clip.TotalDurationSec, 0.1f, $"{label} duration too short");

            for (int i = 0; i < clip.Frames.Length; i++)
            {
                Assert.IsNotNull(clip.Frames[i], $"{label} frame {i} is null");
                Assert.AreEqual(128, (int)clip.Frames[i].rect.width, $"{label} frame {i} must be 128px wide");
                Assert.AreEqual(128, (int)clip.Frames[i].rect.height, $"{label} frame {i} must be 128px tall");
            }

            if (!string.IsNullOrEmpty(expectedEvent))
            {
                bool found = false;
                if (clip.Events != null)
                {
                    for (int i = 0; i < clip.Events.Length; i++)
                    {
                        if (clip.Events[i].EventName == expectedEvent) { found = true; break; }
                    }
                }
                Assert.IsTrue(found, $"{label} missing expected event '{expectedEvent}'");
            }
        }
    }
}
