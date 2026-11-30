using System.Reflection;
using EmpireAtWar.ViewComponents.Health;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Weapon
{
    [Category("Combat")]
    public sealed class ShieldBoostFadeTests
    {
        private const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject _root;
        private Shield _shield;
        private MeshRenderer _renderer;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Shield boost test");
            _root.AddComponent<MeshFilter>();
            _renderer = _root.AddComponent<MeshRenderer>();
            _shield = _root.AddComponent<Shield>();
            typeof(Shield).GetField("shieldRenderer", PRIVATE_INSTANCE).SetValue(_shield, _renderer);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        [Test]
        public void ShieldsDroppingToZero_FadeTheBoostedShellInsteadOfCuttingIt()
        {
            _shield.SetActive(true);
            _shield.SetBoosted(true);
            SetBoostLevel(1f);

            _shield.SetActive(false);
            Assert.That(BoostLevel, Is.EqualTo(1f), "Losing shields must not reset the boost fade.");
            Assert.That(_renderer.enabled, Is.True);

            LateUpdate();
            Assert.That(_renderer.enabled, Is.True, "The shell keeps drawing while it fades out.");

            _shield.SetActive(true);
            LateUpdate();
            Assert.That(BoostLevel, Is.GreaterThan(0f), "Shields returning resume from the current level.");
        }

        [Test]
        public void ReleasedShield_GoesDarkAtOnce()
        {
            _shield.SetActive(true);
            _shield.SetBoosted(true);
            SetBoostLevel(1f);

            // ShieldComponent.Dispose clears the boost before deactivating.
            _shield.SetBoosted(false);
            _shield.SetActive(false);

            Assert.That(BoostLevel, Is.Zero);
            Assert.That(_renderer.enabled, Is.False);
        }

        private float BoostLevel => (float)typeof(Shield).GetField("_boostLevel", PRIVATE_INSTANCE).GetValue(_shield);

        private void SetBoostLevel(float level) =>
            typeof(Shield).GetField("_boostLevel", PRIVATE_INSTANCE).SetValue(_shield, level);

        private void LateUpdate() =>
            typeof(Shield).GetMethod("LateUpdate", PRIVATE_INSTANCE).Invoke(_shield, null);
    }
}
