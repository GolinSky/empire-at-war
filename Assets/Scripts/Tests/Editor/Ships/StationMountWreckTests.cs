using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ships")]
    public sealed class StationMountWreckTests
    {
        private const string SHIP_LIT_SHADER = "EmpireAtWar/Ship Lit";
        private const string WRECK_SHADER_PATH = "Assets/Art/Shaders/Units/ShipWreck.shader";
        private const string STATIONS = "Assets/Prefabs/Models/Stations";

        private readonly List<Object> _created = new List<Object>();
        private Shader _wreckShader;
        private UnitWreckData _data;
        private GameObject _art;
        private MeshRenderer _hull;
        private GameObject _lights;
        private Material _source;

        [SetUp]
        public void SetUp()
        {
            _wreckShader = AssetDatabase.LoadAssetAtPath<Shader>(WRECK_SHADER_PATH);
            _data = Track(ScriptableObject.CreateInstance<UnitWreckData>());
            _source = Track(new Material(Shader.Find(SHIP_LIT_SHADER)));
            _art = Track(new GameObject("Art"));
            _art.transform.position = new Vector3(50f, 0f, 0f);
            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.transform.SetParent(_art.transform, false);
            _hull = mesh.GetComponent<MeshRenderer>();
            _hull.sharedMaterial = _source;
            _lights = new GameObject("Lights");
            _lights.transform.SetParent(_art.transform, false);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created) Object.DestroyImmediate(created);
            _created.Clear();
        }

        [Test]
        public void Break_SwapsHullToWreckMaterialsAndHidesHelpers()
        {
            var wreck = new StationMountWreck(_art, new Renderer[] { _hull });

            wreck.Break(_wreckShader, _data, Vector3.zero, 0f, 0.5f);
            Track(_hull.sharedMaterial);

            Assert.That(wreck.IsBroken, Is.True);
            Assert.That(_art.activeSelf, Is.True, "The art stays visible while it floats away.");
            Assert.That(_hull.sharedMaterial.shader, Is.EqualTo(_wreckShader));
            Assert.That(_lights.activeSelf, Is.False, "Light overlays have no wreck copy and go out at once.");
        }

        [Test]
        public void Restore_PutsBackSourceMaterialsAndHelpers()
        {
            var wreck = new StationMountWreck(_art, new Renderer[] { _hull });
            wreck.Break(_wreckShader, _data, Vector3.zero, 0f, 0.5f);
            Track(_hull.sharedMaterial);

            wreck.Restore();

            Assert.That(wreck.IsBroken, Is.False);
            Assert.That(_hull.sharedMaterial, Is.SameAs(_source));
            Assert.That(_lights.activeSelf, Is.True);
        }

        [Test]
        public void Break_ArtWithoutHullRenderers_HidesAndRestoreShowsIt()
        {
            var wreck = new StationMountWreck(_art, new Renderer[0]);

            wreck.Break(_wreckShader, _data, Vector3.zero, 0f, 0.5f);
            Assert.That(_art.activeSelf, Is.False);

            wreck.Restore();
            Assert.That(_art.activeSelf, Is.True);
        }

        [Test]
        public void StationViews_HaveTheWreckShaderAssigned()
        {
            int views = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { STATIONS }))
            {
                var view = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (!view.TryGetComponent(out StationLevelComponent levelView)) continue;
                views++;
                Object shader = new SerializedObject(levelView).FindProperty("wreckShader").objectReferenceValue;
                Assert.That(shader, Is.EqualTo(_wreckShader), view.name);
            }

            Assert.That(views, Is.GreaterThan(0));
        }

        private T Track<T>(T created) where T : Object
        {
            _created.Add(created);
            return created;
        }
    }
}
