using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Editor.Rendering;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Map")]
    public sealed class MatchNebulaTests
    {
        private const string PREFAB = "Assets/Prefabs/Vfx/Nebula/SkirmishVolumetricNebulaClouds.prefab";

        [Test]
        public void MatchLoads_SelectAllCompositionsWithoutRepeatingOrChangingGameplayRandom()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB);
            int variantCount = new SerializedObject(source.GetComponent<MatchNebula>()).FindProperty("variants").arraySize;
            var awake = typeof(MatchNebula).GetMethod("Awake",BindingFlags.Instance | BindingFlags.NonPublic);
            var seen = new HashSet<int>();
            int previous = -1;
            var randomState = Random.state;
            const int MIN_MATCHES = 60;
            int maxMatches = Mathf.Max(MIN_MATCHES, variantCount * 32);
            for (int i = 0; i < maxMatches; i++)
            {
                var instance = Object.Instantiate(source);
                try
                {
                    var nebula = instance.GetComponent<MatchNebula>();
                    awake.Invoke(nebula,null);
                    Assert.That(nebula.SelectedVariant,Is.InRange(0,variantCount - 1));
                    Assert.That(nebula.SelectedVariant,Is.Not.EqualTo(previous));
                    previous = nebula.SelectedVariant;
                    seen.Add(previous);
                    Assert.That(instance.GetComponentInChildren<MeshRenderer>().sharedMaterial,Is.Not.Null);
                }
                finally { Object.DestroyImmediate(instance); }
                if (i + 1 >= MIN_MATCHES && seen.Count == variantCount) break;
            }
            Assert.That(seen.Count,Is.EqualTo(variantCount));
            Assert.That(Random.state,Is.EqualTo(randomState));
        }

        [Test]
        public void Prefab_HasOneVolumeAndDistinctBakedFieldsWithValidShaders()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB);
            Assert.That(source.GetComponentsInChildren<MeshRenderer>().Length,Is.EqualTo(1));
            Assert.That(source.GetComponentsInChildren<ParticleSystem>(),Is.Empty);
            var serialized = new SerializedObject(source.GetComponent<MatchNebula>());
            Assert.That(serialized.FindProperty("volumeRenderer").objectReferenceValue,Is.Not.Null);
            var variants = serialized.FindProperty("variants");
            Assert.That(variants.arraySize,Is.GreaterThan(1));
            var textures = new HashSet<Texture>();
            for (int i = 0; i < variants.arraySize; i++)
            {
                var material = (Material)variants.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(material.shader.isSupported,Is.True);
                Assert.That(ShaderUtil.ShaderHasError(material.shader),Is.False);
                var texture = material.GetTexture("_CloudField") as Texture3D;
                Assert.That(texture,Is.Not.Null);
                Assert.That(texture.depth,Is.GreaterThan(1));
                Assert.That(material.GetTexture("_DetailTex"),Is.Not.Null);
                Assert.That(textures.Add(texture),Is.True);
            }
        }

        [Test]
        public void Stars_FillTheWholeSkyAsOneStaticMesh()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(StarSphereMeshBuilder.PREFAB_PATH);
            Assert.That(source.GetComponentsInChildren<ParticleSystem>(),Is.Empty,"No per-frame star particles");
            Transform stars = source.transform.Find(StarSphereMeshBuilder.STARS_OBJECT);
            Assert.That(stars,Is.Not.Null);
            var renderer = stars.GetComponent<MeshRenderer>();
            Assert.That(renderer.shadowCastingMode,Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader),Is.False);
            Mesh mesh = stars.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh,Is.EqualTo(AssetDatabase.LoadAssetAtPath<Mesh>(StarSphereMeshBuilder.MESH_PATH)));
            Assert.That(mesh.subMeshCount,Is.EqualTo(1),"One draw call");

            // The old slab ended above ~35° below the horizon; every octant of the sky must now hold stars.
            var octants = new int[8];
            foreach (Vector3 direction in mesh.vertices)
            {
                Assert.That(direction.magnitude,Is.EqualTo(1f).Within(1e-3f));
                octants[(direction.x > 0 ? 1 : 0) + (direction.y > 0 ? 2 : 0) + (direction.z > 0 ? 4 : 0)]++;
            }

            int perOctant = mesh.vertexCount / 8;
            foreach (int count in octants)
                Assert.That(count,Is.InRange(perOctant * 0.8f,perOctant * 1.2f),"Stars spread evenly over the sky");
        }
    }
}
