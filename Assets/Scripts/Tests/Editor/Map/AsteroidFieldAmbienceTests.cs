using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Map")]
    public sealed class AsteroidFieldAmbienceTests
    {
        private const string PREFAB_PATH = "Assets/Prefabs/Vfx/AsteroidFieldAmbience.prefab";
        private const string SCENE_CONTEXT_PATH = "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab";
        private const int SEED = 3;

        [Test]
        public void NoFields_BuildsAnEmptyMesh()
        {
            Mesh mesh = AsteroidFieldAmbienceMesh.Create(Array.Empty<AsteroidField>(), SEED);
            try
            {
                Assert.That(mesh.vertexCount, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void CompactField_GetsSwarmAndRingInsideTheBounds()
        {
            var volumes = new[]
            {
                new FieldVolume(new Vector3(1000f, 0f, 500f), 150f),
                new FieldVolume(new Vector3(1200f, 0f, 520f), 120f)
            };
            AsteroidField field = Field(volumes);
            Mesh mesh = AsteroidFieldAmbienceMesh.Create(new[] { field }, SEED);
            try
            {
                Assert.That(mesh.vertexCount, Is.GreaterThan(0));
                Assert.That(mesh.vertexCount % 4, Is.Zero, "Cards are quads");
                Assert.That(mesh.subMeshCount, Is.EqualTo(1), "One draw call");
                foreach (FieldVolume volume in volumes)
                {
                    Assert.That(mesh.bounds.Contains(new Vector3(volume.Center.x, field.Floor, volume.Center.z)), Is.True);
                    Assert.That(mesh.bounds.Contains(new Vector3(volume.Center.x, field.Ceiling, volume.Center.z)), Is.True);
                }

                // The ring circles the whole field, so the bounds reach past every volume edge.
                float fieldEdge = volumes[1].Center.x + volumes[1].Radius;
                Assert.That(mesh.bounds.max.x, Is.GreaterThan(fieldEdge));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void CrowdedMap_StaysInsideTheCardBudget()
        {
            var fields = new List<AsteroidField>();
            for (int i = 0; i < 60; i++)
            {
                var volumes = new List<FieldVolume>();
                for (int j = 0; j < 8; j++)
                    volumes.Add(new FieldVolume(new Vector3(i * 700f, 0f, j * 400f), 300f));
                fields.Add(Field(volumes));
            }

            Mesh mesh = AsteroidFieldAmbienceMesh.Create(fields, SEED);
            try
            {
                Assert.That(mesh.vertexCount / 4, Is.InRange(1, AsteroidFieldAmbienceMesh.MAX_CARDS));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Configure_ShowsCardsOnlyWhenTheMapHasFields()
        {
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH));
            try
            {
                AsteroidFieldAmbience ambience = instance.GetComponent<AsteroidFieldAmbience>();
                MeshRenderer renderer = instance.GetComponent<MeshRenderer>();
                Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("EmpireAtWar/Vfx/Asteroid Field Ambience"));

                ambience.Configure(new[] { Field(new[] { new FieldVolume(Vector3.zero, 200f) }) });
                Mesh first = instance.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(renderer.enabled, Is.True);
                Assert.That(first.vertexCount, Is.GreaterThan(0));

                ambience.Configure(Array.Empty<AsteroidField>());
                Assert.That(renderer.enabled, Is.False);
                Assert.That(first == null, Is.True, "A rebuilt map releases the previous mesh");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void BattlePrefab_BuildsFieldAmbienceWithTheMap()
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(SCENE_CONTEXT_PATH);
            BattleMapBuilder map = root.GetComponentInChildren<BattleMapBuilder>(true);
            var ambience = (AsteroidFieldAmbience)new SerializedObject(map).FindProperty("fieldAmbience")
                .objectReferenceValue;
            Assert.That(ambience, Is.Not.Null);
            Assert.That(ambience.transform.IsChildOf(root.transform), Is.True);
        }

        private static AsteroidField Field(IReadOnlyList<FieldVolume> volumes) =>
            new AsteroidField(volumes, Array.Empty<AsteroidSpot>(), -150f, 110f);
    }
}
