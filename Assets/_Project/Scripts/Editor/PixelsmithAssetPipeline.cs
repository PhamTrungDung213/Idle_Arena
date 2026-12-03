using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AIArena.Data;
using AIArena.Visuals;
using TMPro;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace AIArena.Editor
{
    /// <summary>
    /// End-to-end Pixelsmith Unity Asset Pipeline:
    /// 1. Configures Point/Uncompressed TextureImporters for 2.5D Environment (PPU=32),
    ///    all 20 Hero Animation sprite sheets (128x128/cell Multiple slice via ISpriteEditorDataProvider, foot pivot),
    ///    4 Hero Portraits (128x128), 16 RPG Skill & Status Icons (128x128), and 6 RPG 9-Slice UI frames.
    /// 2. Parses exact per-frame duration_ms and "hit"/"land" events from Pixelsmith JSON into 4 HeroAnimationSetSO assets.
    /// 3. Builds SkillIconLibrarySO (16 icons).
    /// 4. Saves 4 standalone Hero Prefabs under Assets/_Project/Prefabs/Heroes/:
    ///    Hero_Warrior.prefab, Hero_Mage.prefab, Hero_Archer.prefab, Hero_Paladin.prefab.
    /// </summary>
    public static class PixelsmithAssetPipeline
    {
        public const string ArtRoot = "Assets/_Project/Art/Pixelsmith";
        public const string EnvDir = ArtRoot + "/Environment";
        public const string HeroesDir = ArtRoot + "/Heroes";
        public const string IconsDir = ArtRoot + "/SkillIcons";
        public const string DramaIconsDir = ArtRoot + "/DramaIcons";
        public const string UiDir = ArtRoot + "/UI";
        public const string AvatarsDir = "Assets/_Project/Art/Sprites/Avatars";
        public const string AnimConfigDir = "Assets/_Project/Configs/Animations";
        public const string HeroPrefabDir = "Assets/_Project/Prefabs/Heroes";

        private static readonly (HeroClassType cls, string key)[] HeroSpecs =
        {
            (HeroClassType.Warrior, "Warrior"),
            (HeroClassType.Mage,    "Mage"),
            (HeroClassType.Archer,  "Archer"),
            (HeroClassType.Paladin, "Paladin"),
        };

        private static readonly string[] AnimNames = { "Idle", "Attack", "Skill", "Hurt", "Death" };

        #region Pixelsmith JSON DTOs
        [Serializable] private sealed class PsJsonRoot { public PsJsonFrame[] frames; public PsJsonMeta meta; }
        [Serializable] private sealed class PsJsonFrame { public string filename; public PsJsonRect frame; public int duration; }
        [Serializable] private sealed class PsJsonRect { public int x, y, w, h; }
        [Serializable] private sealed class PsJsonMeta { public PsJsonPixelsmith pixelsmith; }
        [Serializable] private sealed class PsJsonPixelsmith { public int cellWidth, cellHeight, columns, ppu; public string pivot; public bool loop; public PsJsonEvent[] events; }
        [Serializable] private sealed class PsJsonEvent { public int frame; public string name; }
        #endregion

        [MenuItem("Tools/AI Arena/Pixelsmith/Import Assets & Build 4 Hero Prefabs")]
        public static void RunStandaloneMenu()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            var heroMat = UrpAndVfxPrefabBuilder.EnsureHeroMaterial();
            var uiFont = PixelAssetImporterTool.EnsureVietnameseTmpFont();
            RunFullPixelsmithImportAndBuild(db, heroMat, uiFont);
        }

        public static void RunFullPixelsmithImportAndBuild(GameDatabaseConfig db, Material heroMat, TMP_FontAsset vnFont)
        {
            EnsureDir(AnimConfigDir);
            EnsureDir(HeroPrefabDir);
            EnsureGroundShadowSpriteFile();

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureEnvironmentTextures();
            ConfigureSkillIconTextures();
            ConfigureUiAndPortraitTextures();
            ConfigureAll20HeroAnimationSheets();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            SkillIconLibrarySO iconLib = BuildSkillIconLibrary();
            if (db != null)
            {
                db.SkillIcons = iconLib;
                WireDramaSpriteIcons(db.HighlightConfig);
                if (db.SeasonConfig != null) SeasonCatalogBuilder.BuildCatalog(db.SeasonConfig);
                EditorUtility.SetDirty(db);
            }

            var animSets = new Dictionary<HeroClassType, HeroAnimationSetSO>();
            var prefabs = new Dictionary<HeroClassType, GameObject>();

            foreach (var (cls, key) in HeroSpecs)
            {
                HeroAnimationSetSO animSet = BuildHeroAnimationSet(cls, key);
                animSets[cls] = animSet;
                GameObject prefab = BuildAndSaveHeroPrefab(cls, key, animSet, heroMat, vnFont);
                prefabs[cls] = prefab;

                if (db != null)
                {
                    HeroClassConfig cfg = db.GetClassConfig(cls);
                    if (cfg != null)
                    {
                        cfg.AnimationSet = animSet;
                        cfg.HeroPrefab = prefab;
                        if (animSet.DefaultIdleSprite != null) cfg.HeroSprite = animSet.DefaultIdleSprite;
                        if (animSet.PortraitSprite != null) cfg.PortraitSprite = animSet.PortraitSprite;
                        EditorUtility.SetDirty(cfg);
                    }
                }
            }

            // Also refresh the 4 AI Personality Avatars with the new NAM-PIXEL portraits
            if (db != null && db.Personalities != null)
            {
                string[] aiKeys = { "Bip", "Coc", "Muu", "Keo" };
                for (int i = 0; i < db.Personalities.Count && i < aiKeys.Length; i++)
                {
                    var p = db.Personalities[i];
                    if (p == null) continue;
                    Sprite avt = LoadSprite($"{AvatarsDir}/Avatar_{aiKeys[i]}.png")
                                 ?? LoadSprite($"{UiDir}/Avatar_{aiKeys[i]}.png");
                    if (avt != null)
                    {
                        p.AvatarSprite = avt;
                        EditorUtility.SetDirty(p);
                    }
                }
            }

            // Also keep legacy HeroUnit.prefab aligned with the new 2.5D Pixelsmith Warrior structure as safe fallback
            if (animSets.TryGetValue(HeroClassType.Warrior, out var warSet))
            {
                BuildAndSaveHeroPrefab(HeroClassType.Warrior, "HeroUnit", warSet, heroMat, vnFont, isLegacyFallbackName: true);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Pixelsmith] Imported 2.5D Environment, 20 Hero Animations, 16 Skill Icons, 6 RPG 9-Slice UI sprites, and saved 4 Hero Prefabs in Assets/_Project/Prefabs/Heroes/!");
        }

        private static void EnsureDir(string assetDir)
        {
            if (!Directory.Exists(assetDir)) Directory.CreateDirectory(assetDir);
        }

        private static void EnsureGroundShadowSpriteFile()
        {
            string path = $"{UiDir}/Shadow_HeroOval.png";
            if (File.Exists(path)) return;
            EnsureDir(UiDir);
            const int w = 48, h = 18;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color[w * h];
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = (x - cx) / (w * 0.46f);
                    float ny = (y - cy) / (h * 0.44f);
                    float r2 = nx * nx + ny * ny;
                    if (r2 <= 0.72f) pixels[y * w + x] = new Color(0.05f, 0.06f, 0.11f, 0.56f);
                    else if (r2 <= 1.0f) pixels[y * w + x] = new Color(0.05f, 0.06f, 0.11f, 0.28f);
                    else pixels[y * w + x] = Color.clear;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void ConfigureEnvironmentTextures()
        {
            ConfigureSingleSprite($"{EnvDir}/Arena_IsoRoom.png", 32f, new Vector2(0.5f, 0.5f), Vector4.zero);
            ConfigureSingleSprite($"{EnvDir}/Arena_CenterShrine.png", 32f, new Vector2(0.5f, 0.25f), Vector4.zero);
            ConfigureSingleSprite($"{EnvDir}/Arena_FrontPillar.png", 32f, new Vector2(0.5f, 0.234f), Vector4.zero);
        }

        private static void ConfigureSkillIconTextures()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { IconsDir });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ConfigureSingleSprite(path, 100f, new Vector2(0.5f, 0.5f), Vector4.zero);
            }
        }

        private static void ConfigureUiAndPortraitTextures()
        {
            ConfigureSingleSprite($"{UiDir}/UI_RpgFrame9Slice.png", 100f, new Vector2(0.5f, 0.5f), new Vector4(12, 12, 12, 12));
            ConfigureSingleSprite($"{UiDir}/UI_RpgCard9Slice.png", 100f, new Vector2(0.5f, 0.5f), new Vector4(12, 12, 12, 12));
            ConfigureSingleSprite($"{UiDir}/UI_ScrollRibbon9Slice.png", 100f, new Vector2(0.5f, 0.5f), new Vector4(16, 8, 16, 8));
            ConfigureSingleSprite($"{UiDir}/UI_SkillSlotFrame.png", 100f, new Vector2(0.5f, 0.5f), new Vector4(8, 8, 8, 8));
            ConfigureSingleSprite($"{UiDir}/UI_UnderFootPill9Slice.png", 32f, new Vector2(0.5f, 0.5f), new Vector4(10, 8, 10, 8));
            ConfigureSingleSprite($"{UiDir}/Icon_WingedHeart.png", 100f, new Vector2(0.5f, 0.5f), Vector4.zero);
            ConfigureSingleSprite($"{UiDir}/Shadow_HeroOval.png", 32f, new Vector2(0.5f, 0.5f), Vector4.zero);
            ConfigureSingleSprite($"{UiDir}/UI_IsoTileDiamond.png", 100f, new Vector2(0.5f, 0.5f), Vector4.zero);

            foreach (var (_, key) in HeroSpecs)
            {
                ConfigureSingleSprite($"{HeroesDir}/Portrait_{key}.png", 100f, new Vector2(0.5f, 0.5f), Vector4.zero);
                ConfigureSingleSprite($"{HeroesDir}/Hero_{key}_Portrait.png", 100f, new Vector2(0.5f, 0.5f), Vector4.zero);
            }

            string[] aiKeys = { "Bip", "Coc", "Muu", "Keo" };
            for (int i = 0; i < aiKeys.Length; i++)
            {
                ConfigureSingleSprite($"{AvatarsDir}/Avatar_{aiKeys[i]}.png", 100f, new Vector2(0.5f, 0.5f), Vector4.zero);
                ConfigureSingleSprite($"{UiDir}/Avatar_{aiKeys[i]}.png", 100f, new Vector2(0.5f, 0.5f), Vector4.zero);
            }

            if (Directory.Exists(DramaIconsDir))
            {
                string[] dramaGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { DramaIconsDir });
                for (int i = 0; i < dramaGuids.Length; i++)
                {
                    ConfigureSingleSprite(AssetDatabase.GUIDToAssetPath(dramaGuids[i]), 100f, new Vector2(0.5f, 0.5f), Vector4.zero);
                }
            }
        }

        private static void ConfigureSingleSprite(string path, float ppu, Vector2 pivot, Vector4 border)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
            if (!Mathf.Approximately(importer.spritePixelsPerUnit, ppu)) { importer.spritePixelsPerUnit = ppu; dirty = true; }
            if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (importer.spriteBorder != border) { importer.spriteBorder = border; dirty = true; }

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            int targetAlign = (Mathf.Approximately(pivot.x, 0.5f) && Mathf.Approximately(pivot.y, 0.5f))
                ? (int)SpriteAlignment.Center
                : (int)SpriteAlignment.Custom;
            SpriteMeshType targetMesh = border != Vector4.zero ? SpriteMeshType.FullRect : settings.spriteMeshType;
            if (settings.spriteAlignment != targetAlign
                || (settings.spritePivot - pivot).sqrMagnitude > 0.00001f
                || settings.spriteMeshType != targetMesh)
            {
                settings.spriteAlignment = targetAlign;
                settings.spritePivot = pivot;
                settings.spriteMeshType = targetMesh;
                importer.SetTextureSettings(settings);
                dirty = true;
            }

            if (dirty) importer.SaveAndReimport();
        }

        private static void ConfigureAll20HeroAnimationSheets()
        {
            // Foot pivot: in our 3.5-head NAM-PIXEL 64x64 grid boots rest at y=59 from top -> 118 in 128x128 -> 10px from bottom!
            var footPivot = new Vector2(0.5f, 10f / 128f);

            var factory = new SpriteDataProviderFactories();
            factory.Init();

            foreach (var (_, heroKey) in HeroSpecs)
            {
                foreach (string animName in AnimNames)
                {
                    string sheetName = $"{heroKey}_{animName}";
                    string pngPath = $"{HeroesDir}/{sheetName}.png";
                    string jsonPath = $"{HeroesDir}/{sheetName}.json";

                    var importer = AssetImporter.GetAtPath(pngPath) as TextureImporter;
                    if (importer == null || !File.Exists(jsonPath))
                    {
                        Debug.LogWarning($"[Pixelsmith] Missing sheet or json: {pngPath}");
                        continue;
                    }

                    var parsed = JsonUtility.FromJson<PsJsonRoot>(File.ReadAllText(jsonPath));
                    int cellW = parsed?.meta?.pixelsmith?.cellWidth > 0 ? parsed.meta.pixelsmith.cellWidth : 128;
                    int cellH = parsed?.meta?.pixelsmith?.cellHeight > 0 ? parsed.meta.pixelsmith.cellHeight : 128;
                    int frameCount = parsed?.frames != null && parsed.frames.Length > 0 ? parsed.frames.Length : 1;

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Multiple;
                    importer.spritePixelsPerUnit = 32f; // Exact pixel-lock with Arena_IsoRoom (PPU=32) -> 0 mixels!
                    importer.filterMode = FilterMode.Point;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.maxTextureSize = 2048;

                    ISpriteEditorDataProvider dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
                    if (dataProvider != null)
                    {
                        dataProvider.InitSpriteEditorDataProvider();
                        var existingRects = dataProvider.GetSpriteRects();
                        var existingByName = new Dictionary<string, SpriteRect>();
                        if (existingRects != null)
                        {
                            for (int r = 0; r < existingRects.Length; r++)
                            {
                                existingByName[existingRects[r].name] = existingRects[r];
                            }
                        }

                        var newRects = new SpriteRect[frameCount];
                        for (int i = 0; i < frameCount; i++)
                        {
                            string sliceName = $"{sheetName}_{i}";
                            int rx = parsed?.frames != null && i < parsed.frames.Length ? parsed.frames[i].frame.x : i * cellW;
                            var rect = new Rect(rx, 0, cellW, cellH);

                            if (existingByName.TryGetValue(sliceName, out var prev))
                            {
                                prev.rect = rect;
                                prev.alignment = SpriteAlignment.Custom;
                                prev.pivot = footPivot;
                                newRects[i] = prev;
                            }
                            else
                            {
                                newRects[i] = new SpriteRect
                                {
                                    name = sliceName,
                                    spriteID = GUID.Generate(),
                                    rect = rect,
                                    alignment = SpriteAlignment.Custom,
                                    pivot = footPivot
                                };
                            }
                        }

                        dataProvider.SetSpriteRects(newRects);
                        dataProvider.Apply();
                    }

                    importer.SaveAndReimport();
                }
            }
        }

        private static void WireDramaSpriteIcons(HighlightAndCommentaryConfigSO cfg)
        {
            if (cfg == null) return;
            cfg.IconBetrayal = LoadSprite($"{DramaIconsDir}/Icon_HlBetrayal.png");
            cfg.IconComeback = LoadSprite($"{DramaIconsDir}/Icon_HlComeback.png");
            cfg.IconRevenge = LoadSprite($"{DramaIconsDir}/Icon_HlRevenge.png");
            cfg.IconWanted = LoadSprite($"{DramaIconsDir}/Icon_HlWanted.png");
            cfg.IconUpset = LoadSprite($"{DramaIconsDir}/Icon_HlUpset.png");
            cfg.IconBigHit = LoadSprite($"{DramaIconsDir}/Icon_HlBigHit.png");
            cfg.IconClutch = LoadSprite($"{DramaIconsDir}/Icon_HlClutch.png");
            cfg.IconLoot = LoadSprite($"{DramaIconsDir}/Icon_HlLoot.png");
            cfg.IconStarFilled = LoadSprite($"{DramaIconsDir}/Icon_StarFilled.png");
            cfg.IconStarEmpty = LoadSprite($"{DramaIconsDir}/Icon_StarEmpty.png");
            cfg.IconRivalrySkull = LoadSprite($"{DramaIconsDir}/Icon_RivalrySkull.png");
            EditorUtility.SetDirty(cfg);
        }

        private static SkillIconLibrarySO BuildSkillIconLibrary()
        {
            string path = "Assets/_Project/Configs/Game/SkillIconLibrary.asset";
            var lib = AssetDatabase.LoadAssetAtPath<SkillIconLibrarySO>(path);
            if (lib == null)
            {
                if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                lib = ScriptableObject.CreateInstance<SkillIconLibrarySO>();
                AssetDatabase.CreateAsset(lib, path);
            }

            lib.BasicAttack = LoadSprite($"{IconsDir}/icon_basic_attack.png");
            lib.WarriorSplitAttack = LoadSprite($"{IconsDir}/icon_warrior_split.png");
            lib.WarriorShieldBreaker = LoadSprite($"{IconsDir}/icon_warrior_breaker.png");
            lib.MageCastFire = LoadSprite($"{IconsDir}/icon_mage_fire.png");
            lib.MageCastWater = LoadSprite($"{IconsDir}/icon_mage_water.png");
            lib.MageCastLightning = LoadSprite($"{IconsDir}/icon_mage_lightning.png");
            lib.MageHealTarget = LoadSprite($"{IconsDir}/icon_mage_heal.png");
            lib.MageChannelCombo = LoadSprite($"{IconsDir}/icon_mage_combo.png");
            lib.ArcherMultiShot = LoadSprite($"{IconsDir}/icon_archer_multi.png");
            lib.ArcherSnipeShot = LoadSprite($"{IconsDir}/icon_archer_snipe.png");
            lib.ArcherMarkedShot = LoadSprite($"{IconsDir}/icon_archer_marked.png");
            lib.PaladinRaiseShield = LoadSprite($"{IconsDir}/icon_paladin_shield.png");
            lib.PaladinShieldBash = LoadSprite($"{IconsDir}/icon_paladin_bash.png");
            lib.StatusBurn = LoadSprite($"{IconsDir}/icon_status_burn.png");
            lib.StatusArmorBreak = LoadSprite($"{IconsDir}/icon_status_armorbreak.png");
            lib.StatusMarked = LoadSprite($"{IconsDir}/icon_status_marked.png");

            EditorUtility.SetDirty(lib);
            return lib;
        }

        private static HeroAnimationSetSO BuildHeroAnimationSet(HeroClassType cls, string heroKey)
        {
            string path = $"{AnimConfigDir}/AnimSet_{heroKey}.asset";
            var animSet = AssetDatabase.LoadAssetAtPath<HeroAnimationSetSO>(path);
            if (animSet == null)
            {
                if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                animSet = ScriptableObject.CreateInstance<HeroAnimationSetSO>();
                AssetDatabase.CreateAsset(animSet, path);
            }

            animSet.ClassType = cls;
            animSet.PortraitSprite = LoadSprite($"{HeroesDir}/Portrait_{heroKey}.png")
                                     ?? LoadSprite($"{HeroesDir}/Hero_{heroKey}_Portrait.png");
            animSet.Idle = BuildClip($"{heroKey}_Idle", defaultLoop: true);
            animSet.Attack = BuildClip($"{heroKey}_Attack", defaultLoop: false);
            animSet.Skill = BuildClip($"{heroKey}_Skill", defaultLoop: false);
            animSet.Hurt = BuildClip($"{heroKey}_Hurt", defaultLoop: false);
            animSet.Death = BuildClip($"{heroKey}_Death", defaultLoop: false);

            EditorUtility.SetDirty(animSet);
            return animSet;
        }

        private static PixelsmithAnimClip BuildClip(string sheetName, bool defaultLoop)
        {
            string pngPath = $"{HeroesDir}/{sheetName}.png";
            string jsonPath = $"{HeroesDir}/{sheetName}.json";

            var clip = new PixelsmithAnimClip { ClipName = sheetName, Loop = defaultLoop };
            Sprite[] allSubSprites = AssetDatabase.LoadAllAssetsAtPath(pngPath)
                .OfType<Sprite>()
                .OrderBy(s =>
                {
                    int idx = s.name.LastIndexOf('_');
                    return idx >= 0 && int.TryParse(s.name.Substring(idx + 1), out int n) ? n : 0;
                })
                .ToArray();

            clip.Frames = allSubSprites;

            if (File.Exists(jsonPath))
            {
                var parsed = JsonUtility.FromJson<PsJsonRoot>(File.ReadAllText(jsonPath));
                if (parsed?.meta?.pixelsmith != null)
                {
                    clip.Loop = parsed.meta.pixelsmith.loop;
                    if (parsed.meta.pixelsmith.events != null && parsed.meta.pixelsmith.events.Length > 0)
                    {
                        clip.Events = new PixelsmithFrameEvent[parsed.meta.pixelsmith.events.Length];
                        for (int i = 0; i < parsed.meta.pixelsmith.events.Length; i++)
                        {
                            clip.Events[i] = new PixelsmithFrameEvent
                            {
                                FrameIndex = parsed.meta.pixelsmith.events[i].frame,
                                EventName = parsed.meta.pixelsmith.events[i].name
                            };
                        }
                    }
                }

                if (parsed?.frames != null && parsed.frames.Length > 0)
                {
                    clip.FrameDurationsSec = new float[parsed.frames.Length];
                    for (int i = 0; i < parsed.frames.Length; i++)
                    {
                        clip.FrameDurationsSec[i] = Mathf.Max(0.03f, parsed.frames[i].duration / 1000f);
                    }
                }
            }

            if (clip.FrameDurationsSec == null || clip.FrameDurationsSec.Length == 0)
            {
                clip.FrameDurationsSec = Enumerable.Repeat(0.11f, Math.Max(1, clip.Frames.Length)).ToArray();
            }

            return clip;
        }

        private static GameObject BuildAndSaveHeroPrefab(
            HeroClassType cls,
            string key,
            HeroAnimationSetSO animSet,
            Material heroMat,
            TMP_FontAsset vnFont,
            bool isLegacyFallbackName = false)
        {
            string prefabName = isLegacyFallbackName ? "HeroUnit" : $"Hero_{key}";
            string prefabPath = $"{HeroPrefabDir}/{prefabName}.prefab";

            var root = new GameObject(prefabName);
            root.transform.localScale = Vector3.one * 0.82f; // Crisp 2.5D diorama proportions with generous floor clearance!

            var sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = animSet != null ? animSet.DefaultIdleSprite : null;
            sr.sharedMaterial = heroMat;
            sr.sortingOrder = 100;

            var anim = root.AddComponent<PixelsmithSpriteAnimator>();
            anim.Wire(sr, animSet);

            var fx = root.AddComponent<HeroShaderFXController>();

            // Isometric ground contact shadow anchored directly under boots at (0, 0, 0)
            var shadowGo = new GameObject("GroundShadow");
            shadowGo.transform.SetParent(root.transform, false);
            shadowGo.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            shadowGo.transform.localScale = new Vector3(1.15f, 0.42f, 1f);
            var shadowSr = shadowGo.AddComponent<SpriteRenderer>();
            shadowSr.sprite = LoadSprite($"{UiDir}/Shadow_HeroOval.png");
            shadowSr.sortingOrder = 98;

            // Paladin Aegis Shield Ring rendered cleanly BEHIND torso so Paladin sprite & under-foot badge stay 100% unobstructed
            var shieldGo = new GameObject("ShieldRing");
            shieldGo.transform.SetParent(root.transform, false);
            shieldGo.transform.localPosition = new Vector3(0f, 1.18f, 0f);
            shieldGo.transform.localScale = Vector3.one * 1.14f;
            var shieldSr = shieldGo.AddComponent<SpriteRenderer>();
            shieldSr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UrpAndVfxPrefabBuilder.SpriteRoot}/VFX/VFX_ShieldRing.png");
            shieldSr.color = new Color(0.55f, 0.92f, 1.0f, 0.44f);
            shieldSr.sortingOrder = 99;
            shieldSr.enabled = false;

            // Active Turn Arrow cleanly above 3.5-head NAM-PIXEL hero's crown/hair
            var arrowGo = new GameObject("TurnIndicator");
            arrowGo.transform.SetParent(root.transform, false);
            arrowGo.transform.localPosition = new Vector3(0f, 3.45f, 0f);
            arrowGo.transform.localScale = Vector3.one * 0.72f;
            var arrowSr = arrowGo.AddComponent<SpriteRenderer>();
            arrowSr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UrpAndVfxPrefabBuilder.SpriteRoot}/VFX/VFX_TurnArrow.png");
            arrowSr.sortingOrder = 125;
            arrowSr.enabled = false;

            // Overhead Pixel-Parchment Speech Bubble
            var bubbleGo = new GameObject("SpeechBubble");
            bubbleGo.transform.SetParent(root.transform, false);
            bubbleGo.transform.localPosition = new Vector3(0f, 3.95f, 0f);
            var bubbleBg = bubbleGo.AddComponent<SpriteRenderer>();
            bubbleBg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UrpAndVfxPrefabBuilder.SpriteRoot}/UI/UI_SpeechBubble9Slice.png");
            bubbleBg.drawMode = SpriteDrawMode.Sliced;
            bubbleBg.size = new Vector2(2.6f, 0.62f);
            bubbleBg.sortingOrder = 158;
            bubbleBg.enabled = false;

            var bubbleTxtGo = new GameObject("BubbleText");
            bubbleTxtGo.transform.SetParent(bubbleGo.transform, false);
            bubbleTxtGo.transform.localPosition = new Vector3(0f, 0.02f, -0.02f);
            var bubbleTmp = bubbleTxtGo.AddComponent<TextMeshPro>();
            bubbleTmp.font = vnFont;
            bubbleTmp.fontSize = 2.2f;
            bubbleTmp.color = new Color(0.11f, 0.085f, 0.14f, 1f);
            bubbleTmp.alignment = TextAlignmentOptions.Center;
            bubbleTmp.textWrappingMode = TextWrappingModes.NoWrap;
            bubbleTmp.sortingOrder = 160;
            bubbleTmp.enabled = false;

            var bubbleView = bubbleGo.AddComponent<HeroSpeechBubbleView>();
            bubbleView.Wire(bubbleBg, bubbleTmp);

            // UNDER-FOOT SKILL TELEGRAPH BADGE (Icon 128x128 + "Cầu Lửa → Cọc" expanding outward right below boots!)
            var badgeGo = new GameObject("UnderFootSkillBadge");
            badgeGo.transform.SetParent(root.transform, false);
            badgeGo.transform.localPosition = new Vector3(0f, -0.46f, 0f);

            var pillBg = badgeGo.AddComponent<SpriteRenderer>();
            pillBg.sprite = LoadSprite($"{UiDir}/UI_UnderFootPill9Slice.png");
            pillBg.drawMode = SpriteDrawMode.Sliced;
            pillBg.size = new Vector2(2.4f, 0.56f);
            pillBg.sortingOrder = 170;
            pillBg.enabled = false;

            var iconGo = new GameObject("SkillIcon");
            iconGo.transform.SetParent(badgeGo.transform, false);
            iconGo.transform.localPosition = new Vector3(-0.90f, 0f, -0.02f);
            iconGo.transform.localScale = Vector3.one * 0.34f;
            var iconSr = iconGo.AddComponent<SpriteRenderer>();
            iconSr.sortingOrder = 172;
            iconSr.enabled = false;

            var lblGo = new GameObject("SkillText");
            lblGo.transform.SetParent(badgeGo.transform, false);
            lblGo.transform.localPosition = new Vector3(0.22f, 0.01f, -0.03f);
            var lblTmp = lblGo.AddComponent<TextMeshPro>();
            lblTmp.font = vnFont;
            lblTmp.fontSize = 2.40f;
            lblTmp.color = new Color(0.984f, 0.953f, 0.706f, 1f);
            lblTmp.alignment = TextAlignmentOptions.Center;
            lblTmp.textWrappingMode = TextWrappingModes.NoWrap;
            lblTmp.sortingOrder = 174;
            lblTmp.enabled = false;

            var badgeView = badgeGo.AddComponent<UnderFootSkillBadgeView>();
            badgeView.Wire(pillBg, iconSr, lblTmp);

            var ctrl = root.AddComponent<HeroVisualController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("_heroRenderer").objectReferenceValue = sr;
            so.FindProperty("_groundShadowRenderer").objectReferenceValue = shadowSr;
            so.FindProperty("_shieldRingRenderer").objectReferenceValue = shieldSr;
            so.FindProperty("_turnIndicatorRenderer").objectReferenceValue = arrowSr;
            so.FindProperty("_shaderFx").objectReferenceValue = fx;
            so.FindProperty("_spriteAnimator").objectReferenceValue = anim;
            so.FindProperty("_underFootBadge").objectReferenceValue = badgeView;
            so.FindProperty("_overheadLabel").objectReferenceValue = null;
            so.FindProperty("_speechBubble").objectReferenceValue = bubbleView;
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return saved;
        }

        public static Sprite LoadSprite(string assetPath)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }
    }
}
