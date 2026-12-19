using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Platform.Graphics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Map")]
    [Category("MapSpaceDust")]
    public sealed class MapSpaceDustTests
    {
        private const string PREFAB_PATH = "Assets/Prefabs/Vfx/MapSpaceDust.prefab";
        private const string SCENE_CONTEXT_PATH = "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab";
        // One draw call; raised from 18000 for the pebble, junk and deep-parallax layers (2026-12-05).
        private const int MAX_VERTEX_BUDGET = 40000;
        // Card kinds, matching AmbientCards.hlsl.
        private const int KIND_SPECK = 0;
        private const int KIND_FOG = 1;
        private const int KIND_PEBBLE = 2;
        private const int KIND_JUNK = 3;
        private const int KIND_DEEP = 4;

        [Test]
        public void BattlePrefab_BindsDustAndItsRenderAssets()
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(SCENE_CONTEXT_PATH);
            BattleMapBuilder map = root.GetComponentInChildren<BattleMapBuilder>(true);
            var mapProperties = new SerializedObject(map);
            var dust = (MapSpaceDust)mapProperties.FindProperty("spaceDust").objectReferenceValue;
            Assert.That(dust, Is.Not.Null, "Generated maps must initialize the ambient field.");
            Assert.That(dust.transform.IsChildOf(root.transform), Is.True);

            var dustProperties = new SerializedObject(dust);
            var renderer = (MeshRenderer)dustProperties.FindProperty("fieldRenderer").objectReferenceValue;
            Assert.That(renderer, Is.Not.Null);
            Assert.That(renderer.sharedMaterial, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("EmpireAtWar/Vfx/Map Space Dust"));
            Assert.That(renderer.sharedMaterial.GetTexture("_MainTex"), Is.Not.Null);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(renderer.receiveShadows, Is.False);
            Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
        }

        [TestCase(4000f)]
        [TestCase(6000f)]
        [TestCase(9000f)]
        public void Configure_UsesWorldMapBoundsAndPreservesFixedGeometry(float side)
        {
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH));
            try
            {
                instance.transform.SetPositionAndRotation(new Vector3(173f, 48f, -91f), Quaternion.Euler(0f, 31f, 0f));
                MapSpaceDust dust = instance.GetComponent<MapSpaceDust>();
                MeshRenderer renderer = instance.GetComponent<MeshRenderer>();
                Mesh mesh = instance.GetComponent<MeshFilter>().sharedMesh;
                var min = new Vector2(-side * 0.5f + 250f, -side * 0.5f - 400f);
                Vector2 max = min + Vector2.one * side;

                const float EDGE_MARGIN = 1500f;
                dust.Configure(min, max, EDGE_MARGIN);

                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector("_MapBounds"), Is.EqualTo(new Vector4(min.x, min.y, max.x, max.y)));
                Assert.That(properties.GetFloat("_EdgeMargin"), Is.EqualTo(EDGE_MARGIN));
                Vector4 altitude = properties.GetVector("_HeightRange");
                Assert.That(renderer.enabled, Is.True);
                Assert.That(renderer.bounds.center, Is.EqualTo(new Vector3(
                    (min.x + max.x) * 0.5f, (altitude.x + altitude.y) * 0.5f, (min.y + max.y) * 0.5f)));

                var cards = new List<Vector4>();
                mesh.GetUVs(1, cards);
                float cornerRadius = cards.Max(card => card.x) * Mathf.Sqrt(2f);
                Assert.That(renderer.bounds.min.y, Is.LessThanOrEqualTo(altitude.x - cornerRadius));
                Assert.That(renderer.bounds.max.y, Is.GreaterThanOrEqualTo(altitude.y + cornerRadius));
                Assert.That(renderer.bounds.min.x, Is.LessThanOrEqualTo(min.x - EDGE_MARGIN - cornerRadius));
                Assert.That(renderer.bounds.max.z, Is.GreaterThanOrEqualTo(max.y + EDGE_MARGIN + cornerRadius));

                dust.Configure(min + Vector2.one * 100f, max + Vector2.one * 100f, EDGE_MARGIN);
                Assert.That(instance.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
                Assert.That(mesh.vertexCount, Is.LessThanOrEqualTo(MAX_VERTEX_BUDGET));
                renderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector("_MapBounds").x, Is.EqualTo(min.x + 100f));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void BiomeDust_AppliesAuthoredMotionAndSurvivesBoundsChanges()
        {
            const string SETTINGS_PATH = "Assets/Settings/Data/Models/Map/PlanetAtmosphereSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<PlanetAtmosphereSettings>(SETTINGS_PATH);
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH));
            try
            {
                MapSpaceDust dust = instance.GetComponent<MapSpaceDust>();
                MeshRenderer renderer = instance.GetComponent<MeshRenderer>();
                var properties = new MaterialPropertyBlock();
                foreach (PlanetBiome biome in Enum.GetValues(typeof(PlanetBiome)))
                {
                    PlanetAtmosphere atmosphere = settings.Get(biome);
                    Assert.That(atmosphere.DustAccent.a, Is.GreaterThan(0f), $"{biome} has no visible accent.");
                    Assert.That(atmosphere.DustAccentDensity, Is.InRange(float.Epsilon, 1f), $"{biome} has no accent particles.");
                    Assert.That(atmosphere.DustAccentStretch, Is.GreaterThanOrEqualTo(1f));
                    dust.ApplyAtmosphere(atmosphere);
                    dust.Configure(Vector2.one * -2400f, Vector2.one * 2400f, 900f);
                    renderer.GetPropertyBlock(properties);
                    var expected = new Vector4(atmosphere.DustAccentDensity, atmosphere.DustAccentStretch,
                        atmosphere.DustAccentDrift.x, atmosphere.DustAccentDrift.y);
                    Assert.That(properties.GetVector("_DustAccentParameters"), Is.EqualTo(expected), biome.ToString());
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void AuthoredVolume_CoversEveryShipTierWithHullMargin()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
            var properties = new SerializedObject(prefab.GetComponent<MapSpaceDust>());
            Vector2 altitude = properties.FindProperty("heightRange").vector2Value;
            string[] tierAssets = AssetDatabase.FindAssets("t:ShipHeightTiersData", new[] { "Assets/Settings/Data/Ship" });
            Assert.That(tierAssets, Is.Not.Empty);
            foreach (string guid in tierAssets)
            {
                ShipHeightTiersData data = AssetDatabase.LoadAssetAtPath<ShipHeightTiersData>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (ShipHeightTier tier in Enum.GetValues(typeof(ShipHeightTier)))
                {
                    float height = data.GetHeight(tier);
                    Assert.That(altitude.x, Is.LessThanOrEqualTo(height - 50f), $"{data.name}/{tier}: lower hull margin");
                    Assert.That(altitude.y, Is.GreaterThanOrEqualTo(height + 50f), $"{data.name}/{tier}: upper hull margin");
                }
            }
        }

        [Test]
        public void BakedField_HasSpecksAcrossTheFullAltitudeRangeAndNoCloudCards()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
            Mesh mesh = prefab.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.vertexCount, Is.InRange(4, MAX_VERTEX_BUDGET));
            Assert.That(mesh.subMeshCount, Is.EqualTo(1), "Keep both layers in one draw.");
            Assert.That(mesh.triangles.Length, Is.EqualTo(mesh.vertexCount / 4 * 6));
            Vector3[] seeds = mesh.vertices;
            var cards = new List<Vector4>();
            mesh.GetUVs(1, cards);
            Assert.That(cards.Count, Is.EqualTo(seeds.Length));
            // Dust clouds are the separate volume (MapDustVolume), never billboard cards.
            Assert.That(cards.Any(card => Mathf.RoundToInt(card.y) == KIND_FOG), Is.False, "Fog cards are baked again");
            foreach (int kind in new[] { KIND_SPECK })
            {
                float[] heights = Enumerable.Range(0, seeds.Length / 4)
                    .Select(index => index * 4)
                    .Where(index => cards[index].y == kind)
                    .Select(index => seeds[index].y).ToArray();
                Assert.That(heights, Is.Not.Empty, $"Missing layer {kind}");
                Assert.That(heights.Min(), Is.InRange(0f, 0.1f));
                Assert.That(heights.Max(), Is.InRange(0.9f, 1f));
                for (int band = 0; band < 8; band++)
                    Assert.That(heights.Any(height => height >= band / 8f && height < (band + 1) / 8f),
                        Is.True, $"Layer {kind} has no particles in altitude band {band}");
            }
        }

        [Test]
        public void BakedField_HasRockJunkAndDeepParallaxLayers()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
            Mesh mesh = prefab.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] seeds = mesh.vertices;
            var cards = new List<Vector4>();
            mesh.GetUVs(1, cards);
            int[] quads = Enumerable.Range(0, seeds.Length / 4).Select(index => index * 4).ToArray();

            foreach (int kind in new[] { KIND_PEBBLE, KIND_JUNK })
            {
                int[] solids = quads.Where(index => Mathf.RoundToInt(cards[index].y) == kind).ToArray();
                Assert.That(solids, Is.Not.Empty, $"Missing layer {kind}");
                Assert.That(solids.Any(index => cards[index].w != 0f), Is.True, $"Layer {kind} never tumbles");
            }

            float[] deepHeights = quads.Where(index => Mathf.RoundToInt(cards[index].y) == KIND_DEEP)
                .Select(index => seeds[index].y).ToArray();
            Assert.That(deepHeights, Is.Not.Empty, "Missing deep parallax layer");
            Assert.That(deepHeights, Is.All.LessThan(0f), "Deep motes sit below the battle altitude range");

            // Deep cards must stay inside the renderer bounds set by Configure, or the field could be culled.
            var properties = new SerializedObject(prefab.GetComponent<MapSpaceDust>());
            Vector2 altitude = properties.FindProperty("heightRange").vector2Value;
            float lowest = altitude.x + deepHeights.Min() * (altitude.y - altitude.x);
            GameObject instance = Object.Instantiate(prefab);
            try
            {
                instance.GetComponent<MapSpaceDust>().Configure(Vector2.one * -2000f, Vector2.one * 2000f, 0f);
                Assert.That(instance.GetComponent<MeshRenderer>().bounds.min.y, Is.LessThanOrEqualTo(lowest));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void BattlePrefab_BindsTheDustVolume()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
            var properties = new SerializedObject(prefab.GetComponent<MapSpaceDust>());
            var volume = (MeshRenderer)properties.FindProperty("volumeRenderer").objectReferenceValue;
            Assert.That(volume, Is.Not.Null, "Dust clouds are drawn by the volume box.");
            Assert.That(volume.transform.IsChildOf(prefab.transform), Is.True);
            Assert.That(volume.enabled, Is.False, "The volume shows only after Configure.");
            Assert.That(volume.sharedMaterial.shader.name, Is.EqualTo("EmpireAtWar/Vfx/Map Dust Volume"));
            Assert.That(volume.sharedMaterial.GetTexture("_NoiseTex"), Is.InstanceOf<Texture3D>());
            Assert.That(volume.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(volume.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
        }

        [Test]
        public void Configure_FitsTheVolumeToTheMapAndItsMargin()
        {
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH));
            try
            {
                instance.transform.SetPositionAndRotation(new Vector3(173f, 48f, -91f), Quaternion.Euler(0f, 31f, 0f));
                MapSpaceDust dust = instance.GetComponent<MapSpaceDust>();
                var volume = (MeshRenderer)new SerializedObject(dust).FindProperty("volumeRenderer").objectReferenceValue;
                Vector2 altitude = new SerializedObject(dust).FindProperty("heightRange").vector2Value;
                const float EDGE_MARGIN = 1500f;
                var min = new Vector2(-3000f, -2500f);
                var max = new Vector2(3200f, 2800f);
                dust.Configure(min, max, EDGE_MARGIN);

                var properties = new MaterialPropertyBlock();
                volume.GetPropertyBlock(properties);
                Vector4 slabMin = properties.GetVector("_SlabMin");
                Vector4 slabMax = properties.GetVector("_SlabMax");
                Assert.That(volume.enabled, Is.True);
                Assert.That((Vector3)slabMin, Is.EqualTo(new Vector3(min.x - EDGE_MARGIN, altitude.x, min.y - EDGE_MARGIN)));
                Assert.That((Vector3)slabMax, Is.EqualTo(new Vector3(max.x + EDGE_MARGIN, altitude.y, max.y + EDGE_MARGIN)));
                Assert.That(properties.GetFloat("_EdgeMargin"), Is.GreaterThanOrEqualTo(EDGE_MARGIN));
                // The box's back faces must cover the whole slab, whatever the dust prefab's own transform.
                Assert.That(volume.bounds.Contains((Vector3)slabMin + Vector3.one), Is.True);
                Assert.That(volume.bounds.Contains((Vector3)slabMax - Vector3.one), Is.True);
                Assert.That(MapSpaceDust.ActiveVolumeCount, Is.GreaterThan(0));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }


        [Test]
        public void Configure_StacksTheLowerCloudsUnderTheOriginalAndCompositesOnce()
        {
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH));
            try
            {
                MapSpaceDust dust = instance.GetComponent<MapSpaceDust>();
                var serialized = new SerializedObject(dust);
                var upper = (MeshRenderer)serialized.FindProperty("volumeRenderer").objectReferenceValue;
                var lower = (MeshRenderer)serialized.FindProperty("lowerVolumeRenderer").objectReferenceValue;
                Assert.That(lower, Is.Not.Null.And.Not.SameAs(upper));
                Assert.That(lower.sharedMaterial, Is.SameAs(upper.sharedMaterial));
                Assert.That(lower.enabled, Is.False, "The lower clouds show only after Configure.");

                dust.Configure(new Vector2(-3000f, -2500f), new Vector2(3200f, 2800f), 1500f);

                var upperProperties = new MaterialPropertyBlock();
                var lowerProperties = new MaterialPropertyBlock();
                upper.GetPropertyBlock(upperProperties);
                lower.GetPropertyBlock(lowerProperties);
                Vector4 upperMin = upperProperties.GetVector("_SlabMin");
                Vector4 lowerMin = lowerProperties.GetVector("_SlabMin");
                Vector4 lowerMax = lowerProperties.GetVector("_SlabMax");
                Assert.That(lower.enabled, Is.True);
                Assert.That(lowerMin.y, Is.LessThan(upperMin.y), "The copy sits under the original clouds.");
                Assert.That(new Vector2(lowerMin.x, lowerMin.z), Is.EqualTo(new Vector2(upperMin.x, upperMin.z)));
                // One shared dust target: exactly one box draws it on screen, and it covers both slabs.
                Assert.That(upperProperties.GetFloat("_Composite"), Is.EqualTo(1f));
                Assert.That(lowerProperties.GetFloat("_Composite"), Is.EqualTo(0f));
                Assert.That(upper.bounds.Contains((Vector3)lowerMin + Vector3.one), Is.True);
                Assert.That(upper.bounds.Contains((Vector3)lowerMax - Vector3.one), Is.True);
                // The original clouds are the faded layer.
                Assert.That(upperProperties.GetFloat("_Opacity"), Is.InRange(0f, 1f));
                Assert.That(upperProperties.GetFloat("_Opacity"), Is.LessThan(lowerProperties.GetFloat("_Opacity")));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void BiomeDust_TintsAndScalesTheVolumeForEveryBiome()
        {
            const string SETTINGS_PATH = "Assets/Settings/Data/Models/Map/PlanetAtmosphereSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<PlanetAtmosphereSettings>(SETTINGS_PATH);
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH));
            try
            {
                MapSpaceDust dust = instance.GetComponent<MapSpaceDust>();
                var volume = (MeshRenderer)new SerializedObject(dust).FindProperty("volumeRenderer").objectReferenceValue;
                var properties = new MaterialPropertyBlock();
                var scales = new List<float>();
                foreach (PlanetBiome biome in Enum.GetValues(typeof(PlanetBiome)))
                {
                    PlanetAtmosphere atmosphere = settings.Get(biome);
                    dust.ApplyAtmosphere(atmosphere);
                    volume.GetPropertyBlock(properties);
                    Color color = properties.GetColor("_DustColor");
                    Assert.That(color.r, Is.EqualTo(atmosphere.DustHaze.r).Within(1e-4f), biome.ToString());
                    Assert.That(color.g, Is.EqualTo(atmosphere.DustHaze.g).Within(1e-4f), biome.ToString());
                    Assert.That(color.b, Is.EqualTo(atmosphere.DustHaze.b).Within(1e-4f), biome.ToString());
                    float scale = properties.GetFloat("_DensityScale");
                    Assert.That(scale, Is.GreaterThan(0f), biome.ToString());
                    scales.Add(scale / atmosphere.DustHaze.a);
                }

                // Denser biome haze → denser dust, in proportion.
                Assert.That(scales, Is.All.EqualTo(scales[0]).Within(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void EveryQualityRenderer_DrawsTheDustVolume()
        {
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                var pipeline = (UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(level);
                Assert.That(pipeline, Is.Not.Null, QualitySettings.names[level]);
                var renderers = new SerializedObject(pipeline).FindProperty("m_RendererDataList");
                for (int i = 0; i < renderers.arraySize; i++)
                {
                    var data = (ScriptableRendererData)renderers.GetArrayElementAtIndex(i).objectReferenceValue;
                    MapDustVolumeFeature[] features = data.rendererFeatures.OfType<MapDustVolumeFeature>().ToArray();
                    Assert.That(features, Has.Length.EqualTo(1), $"{QualitySettings.names[level]}: {data.name}");
                    Assert.That(features[0].isActive, Is.True, data.name);
                    Assert.That(new SerializedObject(features[0]).FindProperty("blurShader").objectReferenceValue,
                        Is.Not.Null, data.name);
                }
            }
        }

        [Test]
        public void DustVolume_UpsamplesAfterTheDecorNebulaAndBeforeTheDustCards()
        {
            const string NEBULA_PATH = "Assets/Prefabs/Vfx/Nebula/SkirmishVolumetricNebulaClouds.prefab";
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(NEBULA_PATH);
            MatchNebula nebula = root.GetComponentInChildren<MatchNebula>(true);
            Assert.That(nebula, Is.Not.Null);
            var variants = new SerializedObject(nebula).FindProperty("variants");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
            var dustProperties = new SerializedObject(prefab.GetComponent<MapSpaceDust>());
            int volumeQueue = ((MeshRenderer)dustProperties.FindProperty("volumeRenderer").objectReferenceValue)
                .sharedMaterial.renderQueue;
            int cardQueue = ((MeshRenderer)dustProperties.FindProperty("fieldRenderer").objectReferenceValue)
                .sharedMaterial.renderQueue;
            // The nebula raymarch clips only against opaque depth: dust in front of it must draw later to cover it.
            for (int i = 0; i < variants.arraySize; i++)
            {
                var material = (Material)variants.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(volumeQueue, Is.GreaterThan(material.renderQueue), material.name);
            }

            Assert.That(volumeQueue, Is.LessThan(cardQueue), "Specks and rocks draw over the dust clouds.");
        }
    }
}
