using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Performance;
using AIArena.Pooling;
using AIArena.Visuals;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AIArena.Editor
{
    /// <summary>
    /// Builds URP 2D Renderer assets, shared Pixel/Particle Materials, pooled VFX & Projectile prefabs,
    /// HeroUnit prefab, and Core service prefabs.
    /// </summary>
    public static class UrpAndVfxPrefabBuilder
    {
        public const string PrefabRoot = "Assets/_Project/Prefabs";
        public const string SpriteRoot = "Assets/_Project/Art/Sprites";
        public const string MatRoot = "Assets/_Project/Art/Materials";

        public static Material EnsureHeroMaterial()
        {
            string path = $"{MatRoot}/PixelHeroFXMat.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("AIArena/PixelHeroFX");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        public static Material EnsureGlowParticleMaterial()
        {
            string path = $"{MatRoot}/GlowAdditiveMat.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            var glowTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{SpriteRoot}/VFX/VFX_GlowOrb.png");
            if (glowTex != null) mat.mainTexture = glowTex;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        public static void EnsureUrp2DRendererAssigned()
        {
            const string renderer2DPath = "Assets/_Project/Art/Materials/AIArena_2DData.asset";
            const string urp2DPath = "Assets/_Project/Art/Materials/AIArena_URP2D.asset";

            var urp2D = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urp2DPath);
            if (urp2D == null)
            {
                if (AssetDatabase.LoadAssetAtPath<Object>(renderer2DPath) != null)
                {
                    AssetDatabase.DeleteAsset(renderer2DPath);
                }

                var renderer2D = ScriptableObject.CreateInstance<Renderer2DData>();
                var reloaderType = typeof(Volume).Assembly.GetType("UnityEngine.Rendering.ResourceReloader");
                var reloadMethod = reloaderType?.GetMethod("TryReloadAllNullIn", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                                ?? reloaderType?.GetMethod("ReloadAllNullIn", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                reloadMethod?.Invoke(null, new object[] { renderer2D, "Packages/com.unity.render-pipelines.universal" });

                AssetDatabase.CreateAsset(renderer2D, renderer2DPath);
                urp2D = UniversalRenderPipelineAsset.Create(renderer2D);
                AssetDatabase.CreateAsset(urp2D, urp2DPath);
                EditorUtility.SetDirty(renderer2D);
                EditorUtility.SetDirty(urp2D);
                AssetDatabase.SaveAssets();
            }

            GraphicsSettings.defaultRenderPipeline = urp2D;
            QualitySettings.renderPipeline = urp2D;
            QualitySettings.antiAliasing = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
        }

        public static VolumeProfile EnsureBloomVolumeProfile()
        {
            const string volPath = "Assets/_Project/Art/Materials/ArenaVolumeProfile.asset";
            var volProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(volPath);
            if (volProfile == null || !volProfile.TryGet<Bloom>(out var existingBloom) || existingBloom == null)
            {
                if (volProfile != null) AssetDatabase.DeleteAsset(volPath);
                volProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(volProfile, volPath);
                var bloom = volProfile.Add<Bloom>(true);
                bloom.name = "Bloom";
                bloom.threshold.overrideState = true; bloom.threshold.value = 1.05f;
                bloom.intensity.overrideState = true; bloom.intensity.value = 0.45f;
                AssetDatabase.AddObjectToAsset(bloom, volProfile);
                EditorUtility.SetDirty(volProfile);
                AssetDatabase.SaveAssets();
            }
            return volProfile;
        }

        public static void BuildVfxAndProjectilePrefabs(VFXLibraryConfig vfxLib, Material particleMat, TMP_FontAsset vnFont)
        {
            vfxLib.Entries.Clear();

            var specs = new (string key, Color color, int count, float speed, float size, float duration)[]
            {
                ("VFX_Slash",         new Color(1f, 0.92f, 0.65f), 14, 3.2f, 0.24f, 0.45f),
                ("VFX_BerserkAura",   new Color(1f, 0.20f, 0.15f), 22, 2.4f, 0.30f, 0.70f),
                ("VFX_FireBurst",     new Color(1f, 0.42f, 0.10f), 24, 3.6f, 0.32f, 0.65f),
                ("VFX_WaterSplash",   new Color(0.25f, 0.78f, 1f), 22, 3.0f, 0.28f, 0.60f),
                ("VFX_Lightning",     new Color(1f, 0.95f, 0.30f), 20, 5.2f, 0.26f, 0.50f),
                ("VFX_ComboNova",     new Color(0.86f, 0.40f, 1f), 36, 4.8f, 0.40f, 0.85f),
                ("VFX_ShieldDome",    new Color(0.40f, 0.92f, 1f), 18, 1.8f, 0.30f, 0.65f),
                ("VFX_ShieldExplode", new Color(1f, 0.85f, 0.22f), 40, 5.5f, 0.38f, 0.80f),
                ("VFX_Heal",          new Color(0.32f, 1f, 0.48f), 18, 2.2f, 0.25f, 0.70f),
                ("VFX_LegendaryDrop", new Color(1f, 0.84f, 0.18f), 38, 4.4f, 0.36f, 1.00f),
            };

            foreach (var s in specs)
            {
                var go = new GameObject(s.key);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = s.duration;
                main.startLifetime = s.duration * 0.85f;
                main.startSpeed = s.speed;
                main.startSize = s.size;
                main.startColor = s.color;
                main.maxParticles = s.count;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var emission = ps.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)s.count) });

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 0.2f;

                var psr = go.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = particleMat;
                psr.sortingOrder = 25;

                go.AddComponent<PoolableVFX>();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabRoot}/VFX/{s.key}.prefab");
                Object.DestroyImmediate(go);
                vfxLib.Entries.Add(new VFXEntry { Key = s.key, Prefab = saved, PrewarmCount = 4 });
            }

            var ftGo = new GameObject("VFX_FloatingText");
            var tmp = ftGo.AddComponent<TextMeshPro>();
            tmp.font = vnFont;
            tmp.fontSize = 3.6f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.sortingOrder = 35;
            ftGo.AddComponent<PoolableFloatingText>();
            GameObject ftSaved = PrefabUtility.SaveAsPrefabAsset(ftGo, $"{PrefabRoot}/VFX/VFX_FloatingText.prefab");
            Object.DestroyImmediate(ftGo);
            vfxLib.Entries.Add(new VFXEntry { Key = "FloatingText", Prefab = ftSaved, PrewarmCount = 10 });

            Sprite arrowSpr = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteRoot}/VFX/VFX_ArrowProj.png");
            Sprite orbSpr = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteRoot}/VFX/VFX_GlowOrb.png");
            Sprite sparkSpr = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteRoot}/VFX/VFX_Spark.png");

            var projSpecs = new (string key, Sprite spr, Color col)[]
            {
                ("Projectile_Arrow", arrowSpr, new Color(0.85f, 1f, 0.72f)),
                ("Projectile_Fire",  orbSpr,   new Color(1f, 0.45f, 0.12f)),
                ("Projectile_Water", orbSpr,   new Color(0.28f, 0.80f, 1f)),
                ("Projectile_Bolt",  sparkSpr, new Color(1f, 0.95f, 0.35f)),
            };

            foreach (var p in projSpecs)
            {
                var go = new GameObject(p.key);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = p.spr;
                sr.color = p.col;
                sr.sortingOrder = 22;
                go.AddComponent<PoolableProjectile>();
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabRoot}/Combat/{p.key}.prefab");
                Object.DestroyImmediate(go);
                vfxLib.Entries.Add(new VFXEntry { Key = p.key, Prefab = saved, PrewarmCount = 6 });
            }

            EditorUtility.SetDirty(vfxLib);
        }

        public static void BuildCoreServicePrefabs(GameDatabaseConfig db)
        {
            var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/Compute/CombatRollout.compute");

            var boot = new GameObject("GameBootstrapper");
            boot.AddComponent<GameBootstrapper>().SetReferences(db, compute);
            PrefabUtility.SaveAsPrefabAsset(boot, $"{PrefabRoot}/Core/GameBootstrapper.prefab");
            Object.DestroyImmediate(boot);

            var pool = new GameObject("PoolManager");
            pool.AddComponent<PoolManager>();
            PrefabUtility.SaveAsPrefabAsset(pool, $"{PrefabRoot}/Core/PoolManager.prefab");
            Object.DestroyImmediate(pool);

            var audio = new GameObject("AudioManager");
            audio.AddComponent<AudioManager>();
            PrefabUtility.SaveAsPrefabAsset(audio, $"{PrefabRoot}/Core/AudioManager.prefab");
            Object.DestroyImmediate(audio);

            var vfx = new GameObject("VFXManager");
            vfx.AddComponent<VFXManager>();
            PrefabUtility.SaveAsPrefabAsset(vfx, $"{PrefabRoot}/Core/VFXManager.prefab");
            Object.DestroyImmediate(vfx);

            var gfx = new GameObject("GraphicsQualityController");
            gfx.AddComponent<FocusFrameLimiter>();
            gfx.AddComponent<GraphicsQualityController>();
            PrefabUtility.SaveAsPrefabAsset(gfx, $"{PrefabRoot}/Core/GraphicsQualityController.prefab");
            Object.DestroyImmediate(gfx);
        }
    }
}
