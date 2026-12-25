using System;
using System.Linq;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Composition;
using EmpireAtWar.Game.Content;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Map")]
    public sealed class PlanetCatalogTests
    {
        private const string SETTINGS_PATH = "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset";
        private const string GALLERY_PATH = "Assets/Settings/Data/Models/Map/PlanetGallery.asset";
        private const string SHARED_MESH_FOLDER = "Assets/Art/Models/Planets/Shared/";
        private const string MATERIAL_FOLDER = "Assets/Art/Materials/Models/Planets/Original/";
        private const string TEXTURE_FOLDER = "Assets/Art/Textures/Models/Planets/Original/";

        [Test]
        public void Planets_HaveUniqueIdsKeysAndNames()
        {
            PlanetCatalog catalog = PlanetTestAssets.LoadCatalog();
            Assert.That(catalog.Planets, Is.Not.Empty);
            Assert.That(catalog.Planets.Select(planet => planet.PlanetType), Is.Unique);
            Assert.That(catalog.Planets.Select(planet => planet.Key), Is.Unique);
            Assert.That(catalog.Planets.Select(planet => planet.DisplayName), Is.Unique);
            foreach (PlanetDefinition planet in catalog.Planets)
            {
                Assert.That(planet.Key, Is.Not.Empty, planet.name);
                Assert.That(planet.DisplayName, Is.Not.Empty, planet.name);
                Assert.That(planet.Archetype, Is.Not.Null, planet.name);
                Assert.That(catalog.Get(planet.PlanetType), Is.SameAs(planet));
                Assert.That(catalog.GetByKey(planet.Key), Is.SameAs(planet));
            }
        }

        [Test]
        public void PlanetsNamedInCode_KeepTheirKeys()
        {
            PlanetCatalog catalog = PlanetTestAssets.LoadCatalog();
            Assert.That(catalog.Get(KnownPlanets.CORUSCANT).Key, Is.EqualTo("Coruscant"));
            Assert.That(catalog.Get(TestPlanets.KAMINO).Key, Is.EqualTo("Kamino"));
            Assert.That(catalog.Get(TestPlanets.MON_CALAMARI).Key, Is.EqualTo("MonCalamari"));
        }

        [Test]
        public void PlanetKeys_NameKnownPlanetsAndNumberTheRest()
        {
            const int UNKNOWN_ID = 9999;
            foreach (PlanetDefinition planet in PlanetTestAssets.LoadCatalog().Planets)
                Assert.That(PlanetKeys.Get(planet.PlanetType), Is.EqualTo(planet.Key));
            Assert.That(PlanetKeys.Get((PlanetType)UNKNOWN_ID), Is.EqualTo(UNKNOWN_ID.ToString()));
        }

        [Test]
        public void UnknownPlanet_FailsExplicitly()
        {
            PlanetCatalog empty = ScriptableObject.CreateInstance<PlanetCatalog>();
            try
            {
                Assert.Throws<InvalidOperationException>(() => empty.Get(TestPlanets.CORUSCANT));
                Assert.Throws<InvalidOperationException>(() => empty.GetByKey("Coruscant"));
            }
            finally { UnityEngine.Object.DestroyImmediate(empty); }
        }

        // The project and the battle scene hold the map settings: planet art and menu pictures there load for nothing.
        [Test]
        public void MapSettings_PullNoPlanetPrefabsOrMenuPictures()
        {
            string[] dependencies = AssetDatabase.GetDependencies(SETTINGS_PATH, true);
            // Direct references only: the gallery also reaches decoration textures through the planet definitions.
            string[] pictures = AssetDatabase.GetDependencies(GALLERY_PATH, false)
                .Where(path => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.That(pictures, Is.Not.Empty);
            Assert.That(dependencies.Intersect(pictures), Is.Empty);
            foreach (PlanetDefinition planet in PlanetTestAssets.LoadCatalog().Planets)
                Assert.That(dependencies, Does.Not.Contain(AssetDatabase.GUIDToAssetPath(planet.PrefabKey)), planet.Key);
        }

        [Test]
        public void EverySelectablePlanet_HasBoundPrefabAndSurfaceRenderers()
        {
            var settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            foreach (PlanetType type in PlanetTestAssets.AllTypes())
            {
                PlanetScope prefab = PlanetTestAssets.LoadPrefab(type);
                Assert.That(prefab, Is.Not.Null, $"{PlanetKeys.Get(type)} has no prefab.");
                Assert.That(prefab.View, Is.Not.Null, $"{PlanetKeys.Get(type)} has no view.");
                using (var scope = new SerializedObject(prefab))
                    Assert.That(scope.FindProperty("superWeaponOrigin").objectReferenceValue, Is.Not.Null,
                        $"{PlanetKeys.Get(type)} has no superweapon origin.");
                using (var view = new SerializedObject(prefab.View))
                {
                    SerializedProperty surface = view.FindProperty("planetRenderers");
                    Assert.That(surface.arraySize, Is.GreaterThan(0), $"{PlanetKeys.Get(type)} has no surface renderer.");
                    foreach (string field in new[] { "planetRenderers", "cloudRenderers" })
                    {
                        SerializedProperty renderers = view.FindProperty(field);
                        for (int index = 0; index < renderers.arraySize; index++)
                            Assert.That(renderers.GetArrayElementAtIndex(index).objectReferenceValue, Is.Not.Null,
                                $"{PlanetKeys.Get(type)} has an unbound {field} entry.");
                    }
                }
            }
        }

        [Test]
        public void PlanetSurfaces_ShareOneGpuOnlyMeshAndNewPlanetsLimitCloudOverdraw()
        {
            var sphere = AssetDatabase.LoadAssetAtPath<Mesh>(SHARED_MESH_FOLDER + "PlanetSphere.asset");
            Assert.That(sphere, Is.Not.Null);
            Assert.That(sphere.vertexCount, Is.EqualTo(4753));
            Assert.That(sphere.isReadable, Is.False, "The shared sphere must not retain a CPU geometry copy.");
            var settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            foreach (PlanetType type in PlanetTestAssets.AllTypes())
            {
                using (var view = new SerializedObject(PlanetTestAssets.LoadPrefab(type).View))
                {
                    SerializedProperty surfaces = view.FindProperty("planetRenderers");
                    for (int index = 0; index < surfaces.arraySize; index++)
                    {
                        var renderer = (MeshRenderer)surfaces.GetArrayElementAtIndex(index).objectReferenceValue;
                        Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(sphere),
                            $"{PlanetKeys.Get(type)} duplicates the shared surface geometry.");
                    }
                    if (type == TestPlanets.CORUSCANT || type == TestPlanets.KAMINO) continue;
                    SerializedProperty clouds = view.FindProperty("cloudRenderers");
                    Assert.That(clouds.arraySize, Is.LessThanOrEqualTo(1), $"{PlanetKeys.Get(type)} adds redundant transparent shells.");
                    for (int index = 0; index < clouds.arraySize; index++)
                    {
                        var renderer = (MeshRenderer)clouds.GetArrayElementAtIndex(index).objectReferenceValue;
                        Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(sphere),
                            $"{PlanetKeys.Get(type)} cloud shell duplicates the shared geometry.");
                    }
                }
            }
        }

        [TestCase(TestPlanets.GEONOSIS, "Rings", "w_planet_rings", 2.1f, 2.2f)]
        [TestCase(TestPlanets.KUAT, "building_ring", "eb_station", 1.5f, 1.7f)]
        [TestCase(TestPlanets.KUAT, "Cylinder01", "w_ring_mesh", 1.45f, 1.52f)]
        public void RingedPlanets_BindSourceRingGeometryAndArtworkAtPlanetScale(
            PlanetType type, string part, string texture, float minimumRadiusRatio, float maximumRadiusRatio)
        {
            var settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            PlanetScope prefab = PlanetTestAssets.LoadPrefab(type);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(SHARED_MESH_FOLDER + PlanetKeys.Get(type) + "_" + part + ".asset");
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.isReadable, Is.False);
            MeshFilter[] rings = prefab.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.sharedMesh == mesh).ToArray();
            Assert.That(rings.Length, Is.EqualTo(1), $"{PlanetKeys.Get(type)} must contain one bound {part} ring.");
            MeshFilter ring = rings[0];
            var renderer = ring.GetComponent<MeshRenderer>();
            Assert.That(renderer.bounds.max.y, Is.LessThan(0), "Planet rings must stay below the battle plane.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(MATERIAL_FOLDER + texture + "_Rings.mat");
            Assert.That(material, Is.Not.Null);
            Assert.That(renderer.sharedMaterial, Is.SameAs(material));
            var artwork = AssetDatabase.LoadAssetAtPath<Texture2D>(TEXTURE_FOLDER + texture + "_Rings.png");
            Assert.That(artwork, Is.Not.Null);
            Assert.That(material.GetTexture("_BaseMap"), Is.SameAs(artwork));

            using (var view = new SerializedObject(prefab.View))
            {
                var surface = (MeshRenderer)view.FindProperty("planetRenderers").GetArrayElementAtIndex(0).objectReferenceValue;
                float planetRadius = surface.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x * surface.transform.localScale.x;
                float ringRadius = Mathf.Max(mesh.bounds.extents.x, mesh.bounds.extents.z) * ring.transform.localScale.x;
                Assert.That(ringRadius / planetRadius, Is.InRange(minimumRadiusRatio, maximumRadiusRatio),
                    "Source ring dimensions must be converted to the same scale as the planet surface.");
                Assert.That(ring.transform.localPosition, Is.EqualTo(surface.transform.localPosition));
            }
        }
    }
}
