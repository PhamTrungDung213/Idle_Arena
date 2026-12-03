using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Performance;
using AIArena.Pooling;
using AIArena.StateMachine;
using AIArena.UI;
using AIArena.Visuals;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace AIArena.Editor
{
    /// <summary>
    /// Top-level orchestrator that invokes UrpAndVfxPrefabBuilder, FantasyUIPrefabBuilder, FantasyStageUIBuilder,
    /// SpriteAtlasPrebuildGenerator, and assembles the spacious Square (640x640 / 720x720) MainArena.unity scene.
    /// </summary>
    public static class MainArenaSceneAssembler
    {
        private const string PrefabRoot = UrpAndVfxPrefabBuilder.PrefabRoot;
        private const string SpriteRoot = UrpAndVfxPrefabBuilder.SpriteRoot;
        private const string ScenePath = "Assets/_Project/Scenes/MainArena.unity";

        [MenuItem("Tools/AI Arena/3. Build All Prefabs & Assemble MainArena Scene")]
        public static void BuildEverything()
        {
            PlayerSettings.runInBackground = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PixelAssetImporterTool.ConfigureAllSpritesAndFonts();
            GameDatabaseConfig db = ProjectConfigBuilder.GenerateAllConfigs();
            TMP_FontAsset uiFont = PixelAssetImporterTool.EnsureVietnameseTmpFont();
            TMP_FontAsset serifFont = PixelAssetImporterTool.EnsureFantasySerifTmpFont();
            FantasyThemeConfig theme = db.FantasyTheme;

            Material pixelHeroFxMat = UrpAndVfxPrefabBuilder.EnsureHeroMaterial();
            Material glowParticleMat = UrpAndVfxPrefabBuilder.EnsureGlowParticleMaterial();

            UrpAndVfxPrefabBuilder.BuildVfxAndProjectilePrefabs(db.VFXLibrary, glowParticleMat, uiFont);
            // Import all Pixelsmith 2.5D Environment, 20 Hero Animations (128x128), 16 Skill Icons, 6 RPG 9-Slice UI frames,
            // and save 4 standalone Hero Prefabs (Hero_Warrior, Hero_Mage, Hero_Archer, Hero_Paladin) in Assets/_Project/Prefabs/Heroes/!
            PixelsmithAssetPipeline.RunFullPixelsmithImportAndBuild(db, pixelHeroFxMat, uiFont);
            UrpAndVfxPrefabBuilder.BuildCoreServicePrefabs(db);

            FantasyUIPrefabBuilder.BuildChatTabButtonPrefab(uiFont, theme);
            FantasyUIPrefabBuilder.BuildChatMessageItemPrefab(uiFont, theme);
            FantasyUIPrefabBuilder.BuildCornerHudCardPrefab(uiFont, serifFont, theme);

            AssembleMainArenaScene(db, uiFont, serifFont, theme);
            SpriteAtlasPrebuildGenerator.GenerateAllProjectAtlases();

            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AI Arena] Built ALL Centered Dark Fantasy Prefabs, Palatino+SegoeUI Fonts, 4-Tab Settings, InnerThought Chat, and MainArena.unity!");
        }

        private static void AssembleMainArenaScene(GameDatabaseConfig db, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/Compute/CombatRollout.compute");

            var heroPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Heroes/HeroUnit.prefab")?.GetComponent<HeroVisualController>();
            var tabBtnPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/UI/ChatTabButton.prefab")?.GetComponent<ChatTabButtonView>();
            var msgItemPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/UI/ChatMessageItem.prefab")?.GetComponent<ChatMessageItemView>();
            var cornerCardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/UI/CornerHUDCard.prefab")?.GetComponent<CornerHUDView>();

            // === --- CORE --- ===
            var coreRoot = new GameObject("--- CORE ---");
            var boot = AddChild<GameBootstrapper>("GameBootstrapper", coreRoot.transform);
            boot.SetReferences(db, compute);
            AddChild<SectionController>("SectionController", coreRoot.transform);
            AddChild<ChatManager>("ChatManager", coreRoot.transform);
            AddChild<AudioManager>("AudioManager", coreRoot.transform);
            var vfxMgr = AddChild<VFXManager>("VFXManager", coreRoot.transform);
            AddChild<WindowManager>("WindowManager", coreRoot.transform).SetConfig(db.WindowPresets);

            var gfxGo = new GameObject("GraphicsQualityController");
            gfxGo.transform.SetParent(coreRoot.transform, false);
            gfxGo.AddComponent<FocusFrameLimiter>();
            var gfxCtrl = gfxGo.AddComponent<GraphicsQualityController>();

            // === --- POOLS --- ===
            var poolsRoot = new GameObject("--- POOLS ---");
            AddChild<PoolManager>("PoolManager", poolsRoot.transform);

            // === --- CAMERA & LIGHTING --- ===
            var camRoot = new GameObject("--- CAMERA & LIGHTING ---");
            UrpAndVfxPrefabBuilder.EnsureUrp2DRendererAssigned();
            BuildCameraAndLighting(camRoot.transform, db, gfxCtrl, vfxMgr);

            // === --- ARENA --- ===
            var arenaRoot = new GameObject("--- ARENA ---");
            GameObject heroesStageRoot = BuildArenaStage(arenaRoot, heroPrefab);

            // === --- UI --- ===
            var uiRoot = new GameObject("--- UI ---");
            BuildCanvasAndUI(uiRoot.transform, uiFont, serifFont, theme, boot, tabBtnPrefab, msgItemPrefab, cornerCardPrefab, heroesStageRoot);

            var esGo = new GameObject("EventSystem");
            esGo.transform.SetParent(uiRoot.transform, false);
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void BuildCameraAndLighting(Transform parent, GameDatabaseConfig db, GraphicsQualityController gfxCtrl, VFXManager vfxMgr)
        {
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(parent, false);
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            camGo.tag = "MainCamera";

            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 10.0f; // Square 320x320 ref / 640x640 @ PPU=32 -> 20x20 world units!
            // Seamless exact match to Arena_IsoRoom.png void color (#1C2235) so resizing or opening Chat never shows a seam!
            cam.backgroundColor = new Color(28f / 255f, 34f / 255f, 53f / 255f, 1f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.allowDynamicResolution = false;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<ArenaCameraShake>();

            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            var pp = camGo.AddComponent<PixelPerfectCamera>();
            pp.assetsPPU = 16;
            pp.refResolutionX = 320;
            pp.refResolutionY = 320;
            pp.gridSnapping = PixelPerfectCamera.GridSnapping.PixelSnapping;
            pp.cropFrame = PixelPerfectCamera.CropFrame.None;
            var ppSo = new SerializedObject(pp);
            var warnProp = ppSo.FindProperty("m_ShowResolutionWarning");
            if (warnProp != null) { warnProp.boolValue = false; ppSo.ApplyModifiedPropertiesWithoutUndo(); }

            var volGo = new GameObject("GlobalVolume");
            volGo.transform.SetParent(parent, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = UrpAndVfxPrefabBuilder.EnsureBloomVolumeProfile();

            var globalLight = AddChild<Light2D>("GlobalLight2D", parent);
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.intensity = 0.94f;
            globalLight.color = new Color(0.95f, 0.98f, 1.0f, 1f); // Subtle cool moonlight fill

            // Warm cozy URP 2D Candlelight & Brazier point lights locked to the centered 2.5D altars & central shrine!
            var shrineLight = AddChild<Light2D>("ShrineBrazierLight2D", parent);
            shrineLight.lightType = Light2D.LightType.Point;
            shrineLight.transform.position = new Vector3(0f, -1.60f, 0f);
            shrineLight.color = new Color(1.0f, 0.72f, 0.30f, 1f);
            shrineLight.intensity = 0.42f;
            shrineLight.pointLightInnerRadius = 0.6f;
            shrineLight.pointLightOuterRadius = 4.6f;

            var altar1Light = AddChild<Light2D>("AltarCandleLight1", parent);
            altar1Light.lightType = Light2D.LightType.Point;
            altar1Light.transform.position = new Vector3(2.3f, 0.15f, 0f);
            altar1Light.color = new Color(1.0f, 0.66f, 0.24f, 1f);
            altar1Light.intensity = 0.35f;
            altar1Light.pointLightOuterRadius = 4.2f;

            var altar2Light = AddChild<Light2D>("AltarCandleLight2", parent);
            altar2Light.lightType = Light2D.LightType.Point;
            altar2Light.transform.position = new Vector3(5.6f, -1.75f, 0f);
            altar2Light.color = new Color(1.0f, 0.66f, 0.24f, 1f);
            altar2Light.intensity = 0.35f;
            altar2Light.pointLightOuterRadius = 4.2f;

            var fxLight = AddChild<Light2D>("DynamicFXLight2D", parent);
            fxLight.lightType = Light2D.LightType.Point;
            fxLight.intensity = 0f;
            fxLight.pointLightOuterRadius = 4.5f;

            gfxCtrl.SetReferences(db.GraphicsTiers, vol, new[] { fxLight, shrineLight, altar1Light, altar2Light });
            vfxMgr.SetLibrary(db.VFXLibrary, fxLight);
        }

        private static GameObject BuildArenaStage(GameObject arenaRoot, HeroVisualController heroPrefab)
        {
            // Layer 1: 2.5D Isometric Cutaway Dungeon Room (640x640 @ PPU=32 = 20x20 units).
            // Solid stone diorama + front pillar span py=[80..540] (midpoint py=310 -> +0.31u above sprite center),
            // so placing ArenaBackground at y = -0.31f centers the ENTIRE room dead-center at world (0, 0)!
            var bgGo = new GameObject("ArenaBackground");
            bgGo.transform.SetParent(arenaRoot.transform, false);
            bgGo.transform.position = new Vector3(0f, -0.31f, 0f);
            var bgSr = bgGo.AddComponent<SpriteRenderer>();
            bgSr.sprite = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.EnvDir}/Arena_IsoRoom.png");
            bgSr.sortingOrder = -10;

            // Layer 2: Central Y-Sorted Mossy Flame Shrine on the floor mosaic (0, -2.25), sortingOrder=122!
            // Back heroes (y=-1.62 -> order 116) render BEHIND shrine; front heroes (y=-3.67 -> order 137) render IN FRONT!
            var shrineGo = new GameObject("Arena_CenterShrine");
            shrineGo.transform.SetParent(arenaRoot.transform, false);
            shrineGo.transform.position = new Vector3(0f, -2.25f, 0f);
            var shrineSr = shrineGo.AddComponent<SpriteRenderer>();
            shrineSr.sprite = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.EnvDir}/Arena_CenterShrine.png");
            shrineSr.sortingOrder = 122;

            // Layer 3: Foreground Cutaway Stone Corner Pillar at the front diamond tip (0, -6.11)!
            var pillarGo = new GameObject("Arena_FrontPillar");
            pillarGo.transform.SetParent(arenaRoot.transform, false);
            pillarGo.transform.position = new Vector3(0f, -6.11f, 0f);
            var pillarSr = pillarGo.AddComponent<SpriteRenderer>();
            pillarSr.sprite = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.EnvDir}/Arena_FrontPillar.png");
            pillarSr.sortingOrder = 165;

            // Heroes & Dice live under HeroesStageRoot so PhaseStageRouter shows them cleanly in GĐ3 Combat!
            var heroesStageRoot = new GameObject("HeroesStageRoot");
            heroesStageRoot.transform.SetParent(arenaRoot.transform, false);

            var spRoot = new GameObject("SpawnPoints");
            spRoot.transform.SetParent(heroesStageRoot.transform, false);
            // Staggered isometric diamond formation around Center Shrine (0, -2.25) matching Arena_IsoRoom.png pads:
            // Back heroes stand wider outward (±4.09) while front heroes stand closer inward (±2.21) -> ZERO column overlap!
            Vector3[] isoPedestals =
            {
                new Vector3(-4.09f, -1.62f, 0f), // 0: West-Back (Bíp)
                new Vector3( 4.09f, -1.62f, 0f), // 1: East-Back (Cọc)
                new Vector3(-2.21f, -3.67f, 0f), // 2: Front-Left (Mưu)
                new Vector3( 2.21f, -3.67f, 0f)  // 3: Front-Right (Keo)
            };
            var spawnTransforms = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                var sp = new GameObject($"SpawnCorner_{i}");
                sp.transform.SetParent(spRoot.transform, false);
                sp.transform.position = isoPedestals[i];
                spawnTransforms[i] = sp.transform;
            }

            var diceGo = new GameObject("CenterDiceStage");
            diceGo.transform.SetParent(heroesStageRoot.transform, false);
            diceGo.transform.position = new Vector3(0f, 0.10f, 0f);
            diceGo.transform.localScale = Vector3.one * 1.40f;
            var diceSr = diceGo.AddComponent<SpriteRenderer>();
            diceSr.sortingOrder = 185;
            diceSr.enabled = false;

            var diceSprites = new Sprite[6];
            for (int i = 0; i < 6; i++)
            {
                diceSprites[i] = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/Dice/Dice_{i + 1}.png");
            }

            var warPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Heroes/Hero_Warrior.prefab")?.GetComponent<HeroVisualController>();
            var magPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Heroes/Hero_Mage.prefab")?.GetComponent<HeroVisualController>();
            var arcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Heroes/Hero_Archer.prefab")?.GetComponent<HeroVisualController>();
            var palPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Heroes/Hero_Paladin.prefab")?.GetComponent<HeroVisualController>();

            var stageCtrl = heroesStageRoot.AddComponent<ArenaStageController>();
            stageCtrl.SetReferences(heroPrefab, spawnTransforms, diceSr, diceSprites, warPrefab, magPrefab, arcPrefab, palPrefab);
            return heroesStageRoot;
        }

        private static void BuildCanvasAndUI(
            Transform parent,
            TMP_FontAsset uiFont,
            TMP_FontAsset serifFont,
            FantasyThemeConfig theme,
            GameBootstrapper boot,
            ChatTabButtonView tabBtnPrefab,
            ChatMessageItemView msgItemPrefab,
            CornerHUDView cornerCardPrefab,
            GameObject heroesStageRoot)
        {
            var canvasGo = new GameObject("MainCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(640f, 640f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;
            canvasGo.AddComponent<GraphicRaycaster>();
            canvasGo.AddComponent<SceneWindowDragger>();

            var layoutCtrl = canvasGo.AddComponent<ResponsiveLayoutController>();

            // ArenaViewportRegion holds the 4 Corner HUD Cards + 4 symmetrically centered Phase Stage Views
            var arenaRegion = new GameObject("ArenaViewportRegion", typeof(RectTransform));
            arenaRegion.transform.SetParent(canvasGo.transform, false);
            var arenaRt = arenaRegion.GetComponent<RectTransform>();

            var phase1Stage = FantasyStageUIBuilder.BuildPhase1DraftStage(arenaRegion.transform, uiFont, serifFont, theme);
            var phase2Stage = FantasyStageUIBuilder.BuildPhase2MarketStage(arenaRegion.transform, uiFont, serifFont, theme);
            var phase3Strip = FantasyStageUIBuilder.BuildCombatTurnStrip(arenaRegion.transform, uiFont, theme);
            var phase4Stage = FantasyStageUIBuilder.BuildPhase4VictoryStage(arenaRegion.transform, uiFont, serifFont, theme);
            FantasyStageUIBuilder.BuildCommentaryTicker(arenaRegion.transform, uiFont, theme);

            var stageRouter = canvasGo.AddComponent<PhaseStageRouter>();
            stageRouter.Wire(phase1Stage, phase2Stage, phase3Strip, phase4Stage, heroesStageRoot);

            // Independent Floating, Draggable & Resizable Chat Window (above stages, below top modals)
            var floatingChat = FantasyStageUIBuilder.BuildFloatingChatWindow(canvasGo.transform, uiFont, serifFont, theme, tabBtnPrefab, msgItemPrefab);

            // Top Bar (above stages & floating chat)
            // Build ModalOverlayLayer (y: 0..0.942, exact ViewportSafeArea below TopBar!) so every Modal centers dead-center!
            var modalLayer = new GameObject("ModalOverlayLayer", typeof(RectTransform));
            modalLayer.transform.SetParent(canvasGo.transform, false);
            FantasyUIPrefabBuilder.SetAnchoredRect(modalLayer.GetComponent<RectTransform>(), 0f, 0f, 1f, 0.942f);

            var inspectorModal = FantasyUIPrefabBuilder.BuildAIInspectorModal(modalLayer.transform, uiFont, serifFont, theme);
            var settingsModal = FantasyUIPrefabBuilder.BuildSettingsModal(modalLayer.transform, uiFont, serifFont, theme, boot);
            FantasyStageUIBuilder.BuildSeasonHudAndHallOfFame(arenaRegion.transform, modalLayer.transform, uiFont, serifFont, theme);

            // 4 Corner HUD Cards (always visible in all 4 phases!)
            Vector2[] anchors =
            {
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 0f),
                new Vector2(1f, 0f)
            };
            Vector2[] offsets =
            {
                new Vector2( 6f, -6f),
                new Vector2(-6f, -6f),
                new Vector2( 6f,  6f),
                new Vector2(-6f,  6f)
            };

            for (int i = 0; i < 4; i++)
            {
                var cardObj = (GameObject)PrefabUtility.InstantiatePrefab(cornerCardPrefab.gameObject, arenaRegion.transform);
                cardObj.name = $"CornerHUD_{i}";
                var crt = cardObj.GetComponent<RectTransform>();
                crt.anchorMin = anchors[i];
                crt.anchorMax = anchors[i];
                crt.pivot = anchors[i];
                crt.anchoredPosition = offsets[i];

                var hud = cardObj.GetComponent<CornerHUDView>();
                var hudSo = new SerializedObject(hud);
                hudSo.FindProperty("_aiId").intValue = i;
                hudSo.FindProperty("_inspector").objectReferenceValue = inspectorModal;
                hudSo.ApplyModifiedPropertiesWithoutUndo();
            }

            layoutCtrl.SetReferences(arenaRt, modalLayer.GetComponent<RectTransform>(), floatingChat.DockController, scaler);
            layoutCtrl.ApplyLayout(WindowLayoutMode.CornerBox);

            // Top Bar & Phase Banner Toast (Toast lives inside ModalOverlayLayer so it stays centered over Right Arena!)
            FantasyUIPrefabBuilder.BuildTopBar(canvasGo.transform, uiFont, serifFont, theme, floatingChat, settingsModal, layoutCtrl);
            var toast = FantasyUIPrefabBuilder.BuildPhaseBannerToast(modalLayer.transform, serifFont ?? uiFont, theme);

            // Clean Layering Order on MainCanvas: ArenaViewportRegion < TopBar < LeftChat < ModalOverlayLayer
            floatingChat.transform.SetAsLastSibling();
            modalLayer.transform.SetAsLastSibling();
            toast.transform.SetAsLastSibling();
            inspectorModal.transform.SetAsLastSibling();
            settingsModal.transform.SetAsLastSibling();
        }

        private static T AddChild<T>(string name, Transform parent) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.AddComponent<T>();
        }
    }
}
