using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace AIArena.Editor
{
    /// <summary>
    /// Enforces pixel-perfect TextureImporter rules (Point filter, no mipmaps, uncompressed, PPU=16, 9-slice UI borders),
    /// builds a compact 512x512 Vietnamese TMP_FontAsset, and optimizes all AudioClip importers (Streaming BGM / ADPCM SFX).
    /// </summary>
    public static class PixelAssetImporterTool
    {
        private const string SpritesRoot = "Assets/_Project/Art/Sprites";
        private const string AudioRoot = "Assets/_Project/Audio";
        private const string UiFontTtfPath = "Assets/_Project/Fonts/SegoeUIVN.ttf";
        private const string SerifFontTtfPath = "Assets/_Project/Fonts/PalatinoVN.ttf";
        private const string FallbackFontTtfPath = "Assets/_Project/Fonts/ArialVN.ttf";
        private const string FontAssetPath = "Assets/_Project/Fonts/VietnameseUI_SDF.asset";
        private const string SerifFontAssetPath = "Assets/_Project/Fonts/FantasySerif_VN_SDF.asset";

        [MenuItem("Tools/AI Arena/1. Configure Pixel Sprites, Audio & VN Font")]
        public static void ConfigureAllSpritesAndFonts()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigureSprites();
            OptimizeAllAudioClips();
            EnsureVietnameseTmpFont(forceRebuild: false);
            EnsureFantasySerifTmpFont(forceRebuild: false);
            QualitySettings.antiAliasing = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AI Arena] Configured Pixel Sprites, Audio Importers, and Palatino + Segoe UI Vietnamese 512x512 TMP Fonts.");
        }

        public static void ConfigureSprites()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { SpritesRoot });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                bool dirty = false;
                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    dirty = true;
                }
                if (importer.spriteImportMode != SpriteImportMode.Single)
                {
                    importer.spriteImportMode = SpriteImportMode.Single;
                    dirty = true;
                }
                float targetPpu = IsCanvasNineSliceSprite(path) ? 100f : 16f;
                if (!Mathf.Approximately(importer.spritePixelsPerUnit, targetPpu))
                {
                    importer.spritePixelsPerUnit = targetPpu;
                    dirty = true;
                }
                if (importer.filterMode != FilterMode.Point)
                {
                    importer.filterMode = FilterMode.Point;
                    dirty = true;
                }
                if (importer.mipmapEnabled)
                {
                    importer.mipmapEnabled = false;
                    dirty = true;
                }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    dirty = true;
                }

                Vector4 desiredBorder = GetNineSliceBorder(path);
                if (desiredBorder != Vector4.zero)
                {
                    if (importer.spriteBorder != desiredBorder)
                    {
                        importer.spriteBorder = desiredBorder;
                        dirty = true;
                    }
                    var tSettings = new TextureImporterSettings();
                    importer.ReadTextureSettings(tSettings);
                    if (tSettings.spriteMeshType != SpriteMeshType.FullRect)
                    {
                        tSettings.spriteMeshType = SpriteMeshType.FullRect;
                        importer.SetTextureSettings(tSettings);
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    importer.SaveAndReimport();
                }
            }
        }

        private static bool IsCanvasNineSliceSprite(string assetPath)
        {
            return assetPath.EndsWith("UI_FantasyPanel9Slice.png")
                || assetPath.EndsWith("UI_FantasyBtn9Slice.png")
                || assetPath.EndsWith("UI_BarFrame9Slice.png")
                || assetPath.EndsWith("UI_Panel9Slice.png")
                || assetPath.EndsWith("UI_Button9Slice.png");
        }

        private static Vector4 GetNineSliceBorder(string assetPath)
        {
            if (assetPath.EndsWith("UI_FantasyPanel9Slice.png") || assetPath.EndsWith("UI_FantasyBtn9Slice.png")
                || assetPath.EndsWith("UI_Panel9Slice.png") || assetPath.EndsWith("UI_Button9Slice.png"))
                return new Vector4(4, 4, 4, 4);
            if (assetPath.EndsWith("UI_BarFrame9Slice.png"))
                return new Vector4(2, 2, 2, 2);
            if (assetPath.EndsWith("UI_SpeechBubble9Slice.png"))
                return new Vector4(3, 3, 3, 3);
            return Vector4.zero;
        }

        public static string OptimizeAllAudioClips()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioRoot });
            int bgmCount = 0;
            int sfxCount = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool isBgm = path.Contains("/BGM/") || Path.GetFileName(path).StartsWith("BGM_");
                var sample = importer.defaultSampleSettings;
                bool dirty = false;

                if (!importer.forceToMono)
                {
                    importer.forceToMono = true;
                    dirty = true;
                }

                if (isBgm)
                {
                    bgmCount++;
                    if (!importer.loadInBackground) { importer.loadInBackground = true; dirty = true; }
                    if (sample.loadType != AudioClipLoadType.Streaming) { sample.loadType = AudioClipLoadType.Streaming; dirty = true; }
                    if (sample.compressionFormat != AudioCompressionFormat.Vorbis) { sample.compressionFormat = AudioCompressionFormat.Vorbis; dirty = true; }
                    if (!Mathf.Approximately(sample.quality, 0.60f)) { sample.quality = 0.60f; dirty = true; }
                    if (sample.sampleRateSetting != AudioSampleRateSetting.OverrideSampleRate || sample.sampleRateOverride != 22050u)
                    {
                        sample.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                        sample.sampleRateOverride = 22050u;
                        dirty = true;
                    }
                }
                else
                {
                    sfxCount++;
                    if (importer.loadInBackground) { importer.loadInBackground = false; dirty = true; }
                    if (sample.loadType != AudioClipLoadType.DecompressOnLoad) { sample.loadType = AudioClipLoadType.DecompressOnLoad; dirty = true; }
                    if (sample.compressionFormat != AudioCompressionFormat.ADPCM) { sample.compressionFormat = AudioCompressionFormat.ADPCM; dirty = true; }
                    if (sample.sampleRateSetting != AudioSampleRateSetting.OverrideSampleRate || sample.sampleRateOverride != 22050u)
                    {
                        sample.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                        sample.sampleRateOverride = 22050u;
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    importer.defaultSampleSettings = sample;
                    importer.SaveAndReimport();
                }
            }

            return $"Optimized {bgmCount} BGM (Streaming/Vorbis Q=0.60/Mono) & {sfxCount} SFX/Voice (DecompressOnLoad/ADPCM/Mono/22050Hz)";
        }

        public static TMP_FontAsset EnsureVietnameseTmpFont(bool forceRebuild = false)
        {
            TMP_Settings tmpSettings = EnsureTmpSettingsAsset();
            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(UiFontTtfPath)
                              ?? AssetDatabase.LoadAssetAtPath<Font>(FallbackFontTtfPath);

            TMP_FontAsset fontAsset = EnsureFontAssetInternal(
                FontAssetPath,
                "VietnameseUI_SDF",
                sourceFont,
                samplingPointSize: 32,
                outlineWidth: 0.045f,
                underlayOffsetY: -0.45f,
                forceRebuild: forceRebuild);

            AssignDefaultFontOnSettings(tmpSettings, fontAsset);
            return fontAsset;
        }

        public static TMP_FontAsset EnsureFantasySerifTmpFont(bool forceRebuild = false)
        {
            EnsureTmpSettingsAsset();
            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(SerifFontTtfPath)
                              ?? AssetDatabase.LoadAssetAtPath<Font>(UiFontTtfPath)
                              ?? AssetDatabase.LoadAssetAtPath<Font>(FallbackFontTtfPath);

            return EnsureFontAssetInternal(
                SerifFontAssetPath,
                "FantasySerif_VN_SDF",
                sourceFont,
                samplingPointSize: 32,
                outlineWidth: 0.06f,
                underlayOffsetY: -0.55f,
                forceRebuild: forceRebuild);
        }

        private static TMP_FontAsset EnsureFontAssetInternal(
            string assetPath,
            string assetName,
            Font sourceFont,
            int samplingPointSize,
            float outlineWidth,
            float underlayOffsetY,
            bool forceRebuild)
        {
            if (sourceFont == null)
            {
                Debug.LogWarning($"[AI Arena] Source TTF missing for {assetName}.");
                return null;
            }

            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null && !forceRebuild && existing.atlasWidth <= 512 && existing.sourceFontFile == sourceFont)
            {
                TuneSdfMaterial(existing.material, outlineWidth, underlayOffsetY);
                return existing;
            }

            if (existing != null)
            {
                AssetDatabase.DeleteAsset(assetPath);
            }

            // Compact 512x512 SDF atlas fits all ASCII + Vietnamese diacritics crisply
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                samplingPointSize,
                4,
                GlyphRenderMode.SDFAA,
                512,
                512,
                AtlasPopulationMode.Dynamic,
                true);

            fontAsset.name = assetName;

            string vietnameseChars =
                " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
                "ÀÁÂÃÈÉÊÌÍÒÓÔÕÙÚÝàáâãèéêìíòóôõùúýĂăĐđĨĩŨũƠơƯư" +
                "ẠạẢảẤấẦầẨẩẪẫẬậẮắẰằẲẳẴẵẶặẸẹẺẻẼẽẾếỀềỂểỄễỆệỈỉỊịỌọỎỏỐốỒồỔổỖỗỘộỚớỜờỞởỠỡỢợỤụỦủỨứỪừỬửỮữỰựỲỳỴỵỶỷỸỹ" +
                "·×→▲▼—–…•";
            fontAsset.TryAddCharacters(vietnameseChars);

            string dir = Path.GetDirectoryName(assetPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            AssetDatabase.CreateAsset(fontAsset, assetPath);
            if (fontAsset.atlasTexture != null)
            {
                fontAsset.atlasTexture.name = $"{assetName}_Atlas";
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTexture, fontAsset);
            }
            if (fontAsset.material != null)
            {
                fontAsset.material.name = $"{assetName}_Mat";
                TuneSdfMaterial(fontAsset.material, outlineWidth, underlayOffsetY);
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            return fontAsset;
        }

        private static void TuneSdfMaterial(Material mat, float outlineWidth, float underlayOffsetY)
        {
            if (mat == null) return;
            mat.EnableKeyword("OUTLINE_ON");
            mat.EnableKeyword("UNDERLAY_ON");
            if (mat.HasProperty("_OutlineWidth")) mat.SetFloat("_OutlineWidth", outlineWidth);
            if (mat.HasProperty("_OutlineColor")) mat.SetColor("_OutlineColor", new Color(0.05f, 0.035f, 0.09f, 0.85f));
            if (mat.HasProperty("_FaceDilate")) mat.SetFloat("_FaceDilate", 0.02f);
            if (mat.HasProperty("_UnderlayColor")) mat.SetColor("_UnderlayColor", new Color(0.02f, 0.015f, 0.04f, 0.72f));
            if (mat.HasProperty("_UnderlayOffsetX")) mat.SetFloat("_UnderlayOffsetX", 0.25f);
            if (mat.HasProperty("_UnderlayOffsetY")) mat.SetFloat("_UnderlayOffsetY", underlayOffsetY);
            if (mat.HasProperty("_UnderlayDilate")) mat.SetFloat("_UnderlayDilate", 0.15f);
            if (mat.HasProperty("_UnderlaySoftness")) mat.SetFloat("_UnderlaySoftness", 0.25f);
            EditorUtility.SetDirty(mat);
        }

        private static TMP_Settings EnsureTmpSettingsAsset()
        {
            if (Shader.Find("TextMeshPro/Mobile/Distance Field") == null)
            {
                TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            TMP_Settings existing = Resources.Load<TMP_Settings>("TMP Settings");
            if (existing != null) return existing;

            const string settingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
            return AssetDatabase.LoadAssetAtPath<TMP_Settings>(settingsPath);
        }

        private static void AssignDefaultFontOnSettings(TMP_Settings settings, TMP_FontAsset fontAsset)
        {
            if (settings == null || fontAsset == null) return;
            var so = new SerializedObject(settings);
            var prop = so.FindProperty("m_defaultFontAsset");
            if (prop != null && prop.objectReferenceValue != fontAsset)
            {
                prop.objectReferenceValue = fontAsset;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
            }
        }
    }
}
