// [UNITY-SKILL:SPRITEATLAS]
// [TYPE:PREBUILD]
// Automatically enables SpriteAtlas V2 and packs pixel-perfect project sprites into built-in SpriteAtlases during prebuild.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace AIArena.Editor
{
    public sealed class SpriteAtlasPrebuildGenerator : IPreprocessBuildWithReport
    {
        private const string AtlasRoot = "Assets/_Project/Art/Atlases";
        private const string SpritesRoot = "Assets/_Project/Art/Sprites";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            GenerateAllProjectAtlases();
        }

        public static string GenerateAllProjectAtlases()
        {
            // CRITICAL: Enable SpriteAtlas V2 packing mode so atlases actually batch at runtime and in builds
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;

            if (!Directory.Exists(AtlasRoot))
            {
                Directory.CreateDirectory(AtlasRoot);
            }

            int gameplayCount = GenerateAtlasFromFolders(
                new[]
                {
                    $"{SpritesRoot}/Heroes",
                    $"{SpritesRoot}/Arena",
                    $"{SpritesRoot}/Dice",
                    $"{SpritesRoot}/VFX",
                    $"{PixelsmithAssetPipeline.EnvDir}",
                    $"{PixelsmithAssetPipeline.HeroesDir}"
                },
                $"{AtlasRoot}/Atlas_GameplayPixel.spriteatlasv2",
                includeInBuild: true);

            int uiCount = GenerateAtlasFromFolders(
                new[]
                {
                    $"{SpritesRoot}/Avatars",
                    $"{SpritesRoot}/Weapons",
                    $"{SpritesRoot}/Items",
                    $"{SpritesRoot}/UI",
                    $"{PixelsmithAssetPipeline.IconsDir}",
                    $"{PixelsmithAssetPipeline.UiDir}"
                },
                $"{AtlasRoot}/Atlas_UIPixel.spriteatlasv2",
                includeInBuild: true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return $"SpritePackerMode={EditorSettings.spritePackerMode}, GameplayAtlas={gameplayCount} sprites, UIAtlas={uiCount} sprites";
        }

        private static bool IsValidProjectSprite(string assetPath)
        {
            return assetPath.StartsWith("Assets/") && !assetPath.Contains("/Packages/");
        }

        private static int GenerateAtlasFromFolders(string[] spriteFolders, string atlasPath, bool includeInBuild)
        {
            var existingFolders = spriteFolders.Where(AssetDatabase.IsValidFolder).ToArray();
            if (existingFolders.Length == 0) return 0;

            string[] guids = AssetDatabase.FindAssets("t:Sprite", existingFolders);
            Object[] sprites = guids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(IsValidProjectSprite)
                .Distinct()
                .Select(path => AssetDatabase.LoadAssetAtPath<Sprite>(path))
                .Where(s => s != null)
                .Cast<Object>()
                .ToArray();

            if (sprites.Length == 0)
            {
                Debug.LogWarning($"[SpriteAtlas] No sprites found for {atlasPath}");
                return 0;
            }

            SpriteAtlasAsset atlasAsset;
            if (File.Exists(atlasPath))
            {
                atlasAsset = SpriteAtlasAsset.Load(atlasPath);
                var existingAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
                if (existingAtlas != null)
                {
                    var oldPackables = existingAtlas.GetPackables();
                    if (oldPackables != null && oldPackables.Length > 0)
                    {
                        atlasAsset.Remove(oldPackables);
                    }
                }
            }
            else
            {
                atlasAsset = new SpriteAtlasAsset();
                string dir = Path.GetDirectoryName(atlasPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }

            atlasAsset.Add(sprites);
            SpriteAtlasAsset.Save(atlasAsset, atlasPath);
            AssetDatabase.ImportAsset(atlasPath);

            ConfigurePixelAtlasImporter(atlasPath, includeInBuild);
            return sprites.Length;
        }

        private static void ConfigurePixelAtlasImporter(string atlasPath, bool includeInBuild)
        {
            var importer = AssetImporter.GetAtPath(atlasPath) as SpriteAtlasImporter;
            if (importer == null) return;

            var texSettings = importer.textureSettings;
            texSettings.filterMode = FilterMode.Point;
            texSettings.generateMipMaps = false;
            texSettings.sRGB = true;
            texSettings.readable = false;
            importer.textureSettings = texSettings;

            var packSettings = importer.packingSettings;
            packSettings.padding = 4;
            packSettings.enableTightPacking = false;
            packSettings.enableRotation = false;
            packSettings.enableAlphaDilation = false;
            importer.packingSettings = packSettings;

            var defaultPlatform = new TextureImporterPlatformSettings
            {
                name = "DefaultTexturePlatform",
                overridden = false,
                maxTextureSize = 2048,
                textureCompression = TextureImporterCompression.Uncompressed,
                format = TextureImporterFormat.RGBA32
            };
            importer.SetPlatformSettings(defaultPlatform);

            var standalonePlatform = new TextureImporterPlatformSettings
            {
                name = "Standalone",
                overridden = true,
                maxTextureSize = 2048,
                textureCompression = TextureImporterCompression.Uncompressed,
                format = TextureImporterFormat.RGBA32
            };
            importer.SetPlatformSettings(standalonePlatform);

            importer.includeInBuild = includeInBuild;
            importer.SaveAndReimport();
        }
    }
}
