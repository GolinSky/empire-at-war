using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Map")]
    public sealed class SpinningAsteroidTests
    {
        private const string ROCKS_FOLDER = "Assets/Prefabs/Models/Obstacles/RockyPack";
        private const float TOLERANCE = 0.001f;

        [Test]
        public void RockPrefabs_PadEveryLodRendererAroundTheSamePivot()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { ROCKS_FOLDER });
            Assert.That(guids, Is.Not.Empty);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                SpinningAsteroid asteroid = prefab.GetComponent<SpinningAsteroid>();
                Assert.That(asteroid != null, Is.True, path);

                SerializedProperty renderers = new SerializedObject(asteroid).FindProperty("renderers");
                List<Object> padded = new List<Object>();
                for (int i = 0; i < renderers.arraySize; i++)
                {
                    padded.Add(renderers.GetArrayElementAtIndex(i).objectReferenceValue);
                }

                Renderer[] lodRenderers = prefab.GetComponent<LODGroup>().GetLODs()
                    .SelectMany(lod => lod.renderers).ToArray();
                Assert.That(padded, Is.EquivalentTo(lodRenderers), path);
                Assert.That(padded, Is.EquivalentTo(prefab.GetComponentsInChildren<Renderer>(true)), path);
                foreach (Renderer lodRenderer in lodRenderers)
                {
                    // The shader hashes speed and direction from the renderer's position: LODs must share it.
                    if (lodRenderer.transform != prefab.transform)
                    {
                        Assert.That(lodRenderer.transform.localPosition, Is.EqualTo(Vector3.zero), path);
                        Assert.That(lodRenderer.transform.localRotation, Is.EqualTo(Quaternion.identity), path);
                    }
                }
            }
        }

        [TestCase(0f, 0f, 0f)]
        [TestCase(1.5f, -0.5f, -2f)]
        public void SpinBounds_ContainTheRockAtEveryAngle(float centerX, float centerY, float centerZ)
        {
            Bounds local = new Bounds(new Vector3(centerX, centerY, centerZ), new Vector3(2f, 3f, 5f));
            Bounds spin = AsteroidSpinBounds.Calculate(local);
            spin.Expand(TOLERANCE);
            for (int angle = 0; angle < 360; angle += 15)
            {
                Quaternion rotation = Quaternion.AngleAxis(angle, Vector3.up);
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f,
                        (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = rotation * (local.center + Vector3.Scale(local.extents, sign));
                    Assert.That(spin.Contains(point), Is.True, $"Corner {corner} leaves the bounds at {angle} degrees.");
                }
            }
        }
    }
}
