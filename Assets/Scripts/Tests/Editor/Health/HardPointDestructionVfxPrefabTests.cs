using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.ViewComponents.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Health")]
    public sealed class HardPointDestructionVfxPrefabTests
    {
        [Test]
        public void ModelPrefabs_EnabledDestructionEffectsHaveDedicatedAnchors()
        {
            int checkedHardPoints = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Models" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                HashSet<Transform> anchors = new HashSet<Transform>();
                foreach (HardPoint hardPoint in prefab.GetComponentsInChildren<HardPoint>(true))
                {
                    SerializedObject serialized = new SerializedObject(hardPoint);
                    if (!serialized.FindProperty("spawnDestroyedExplosion").boolValue) continue;
                    Transform anchor = (Transform)serialized.FindProperty("destroyedVfxAnchor").objectReferenceValue;
                    string context = path + "/" + hardPoint.name;
                    Assert.That(anchor, Is.Not.Null, context);
                    Assert.That(anchor, Is.Not.SameAs(hardPoint.transform), context);
                    Assert.That(anchor.root, Is.SameAs(hardPoint.transform.root), context);
                    Assert.That(anchors.Add(anchor), Is.True, context);
                    Assert.That(serialized.FindProperty("destroyedVfxScale").floatValue / prefab.transform.lossyScale.x,
                        Is.InRange(1f, 8f), context);
                    checkedHardPoints++;
                }
            }

            Assert.That(checkedHardPoints, Is.GreaterThan(1000));
        }

        [Test]
        public void ExplosionPrefab_EveryLoopingEmitterIsSustainedAndEveryRendererIsFogHidden()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Vfx/Explosions/HardPointExplosionVfx.prefab");
            SerializedObject serialized = new SerializedObject(prefab.GetComponent<ExplosionVfx>());
            List<Object> sustained = References(serialized.FindProperty("sustainedEmitters"));
            List<Object> renderers = References(serialized.FindProperty("renderers"));

            int looping = 0;
            foreach (ParticleSystem particles in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                Assert.That(renderers, Does.Contain(particles.GetComponent<ParticleSystemRenderer>()), particles.name);
                if (!particles.main.loop) continue;
                looping++;
                Assert.That(sustained, Does.Contain(particles), particles.name);
            }

            // Smoke and flame: a destroyed hardpoint must stay marked after the blast ends.
            Assert.That(looping, Is.GreaterThanOrEqualTo(2));

            // Distance detail only rescales emitters the pool also pauses.
            List<Object> fire = References(serialized.FindProperty("fireEmitters"));
            List<Object> smoke = References(serialized.FindProperty("smokeEmitters"));
            Assert.That(fire, Is.Not.Empty);
            Assert.That(smoke, Is.Not.Empty);
            Assert.That(fire, Is.SubsetOf(sustained));
            Assert.That(smoke, Is.SubsetOf(sustained));
            Assert.That(fire.Intersect(smoke), Is.Empty);

            // Type-specific emitters start hidden so a plain hardpoint never shows them.
            SerializedProperty types = serialized.FindProperty("typeEffects");
            for (int i = 0; i < types.arraySize; i++)
            {
                SerializedProperty effect = types.GetArrayElementAtIndex(i);
                Assert.That(effect.FindPropertyRelative("sizeMultiplier").floatValue, Is.GreaterThan(0f));
                GameObject extras = (GameObject)effect.FindPropertyRelative("extras").objectReferenceValue;
                if (extras == null) continue;
                Assert.That(extras.activeSelf, Is.False, extras.name);
                Assert.That(extras.transform.IsChildOf(prefab.transform), Is.True, extras.name);
            }
        }

        private static List<Object> References(SerializedProperty array)
        {
            List<Object> references = new List<Object>();
            for (int i = 0; i < array.arraySize; i++)
            {
                references.Add(array.GetArrayElementAtIndex(i).objectReferenceValue);
            }

            return references;
        }

        [TestCase("Assets/Prefabs/Models/Ships/Empire/View/RaiderCorvetteShipView.prefab", 1f, 1f)]
        [TestCase("Assets/Prefabs/Models/Ships/Empire/View/ISDIIShipView.prefab", 2f, 3f)]
        [TestCase("Assets/Prefabs/Models/Ships/Rebellion/View/HomeOneShipView.prefab", 3f, 4f)]
        [TestCase("Assets/Prefabs/Models/Ships/Empire/View/ExecutorShipView.prefab", 8f, 8f)]
        public void ShipPrefabs_DestructionEffectSizeMatchesUnit(string path, float minimum, float maximum)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (HardPoint hardPoint in prefab.GetComponentsInChildren<HardPoint>(true))
            {
                SerializedObject serialized = new SerializedObject(hardPoint);
                Assert.That(serialized.FindProperty("destroyedVfxScale").floatValue / prefab.transform.lossyScale.x,
                    Is.InRange(minimum, maximum), hardPoint.name);
            }
        }
    }
}
