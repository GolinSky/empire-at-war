using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Vision;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class UnitFiringHazeTests
    {
        private FireEvents _events;
        private Haze _haze;
        private Fog _fog;
        private UnitFiringHaze _unitHaze;
        private Transform _muzzle;

        [SetUp]
        public void SetUp()
        {
            _events = new FireEvents();
            _haze = new Haze();
            _fog = new Fog();
            _unitHaze = new UnitFiringHaze(_events, _haze, _fog);
            _muzzle = new GameObject("Muzzle").transform;
            _muzzle.position = new Vector3(120f, 10f, -40f);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_muzzle.gameObject);

        [Test]
        public void MainBatterySalvo_LeavesOnePuffNearTheMount()
        {
            _unitHaze.Initialize();

            _events.Raise(Profile(Vector3.one), _muzzle);

            Assert.That(_haze.Puffs, Has.Count.EqualTo(1));
            (Vector3 position, float diameter) = _haze.Puffs[0];
            Assert.That(diameter, Is.GreaterThan(0f));
            Assert.That(Vector3.Distance(position, _muzzle.position), Is.LessThanOrEqualTo(diameter));
        }

        [Test]
        public void PuffDiameter_GrowsWithShotSizeAndStaysBounded()
        {
            _unitHaze.Initialize();
            _events.Raise(Profile(Vector3.one * 0.01f), _muzzle);
            var other = new UnitFiringHaze(_events, _haze, _fog);
            other.Initialize();
            _unitHaze.LateDispose();
            _events.Raise(Profile(Vector3.one * 1000f), _muzzle);

            Assert.That(_haze.Puffs, Has.Count.EqualTo(2));
            Assert.That(_haze.Puffs[1].Diameter, Is.GreaterThan(_haze.Puffs[0].Diameter));
            // Huge shots must not cover the battle in one puff.
            Assert.That(_haze.Puffs[1].Diameter, Is.LessThan(1000f));
        }

        [Test]
        public void RapidSalvos_LeaveOnePuffPerInterval()
        {
            _unitHaze.Initialize();

            _events.Raise(Profile(Vector3.one), _muzzle);
            _events.Raise(Profile(Vector3.one), _muzzle);

            Assert.That(_haze.Puffs, Has.Count.EqualTo(1));
        }

        [Test]
        public void DroppedPuff_DoesNotStartTheInterval()
        {
            _unitHaze.Initialize();
            _haze.Accepts = false;
            _events.Raise(Profile(Vector3.one), _muzzle);

            _haze.Accepts = true;
            _events.Raise(Profile(Vector3.one), _muzzle);

            Assert.That(_haze.Puffs, Has.Count.EqualTo(1));
        }

        [Test]
        public void UnitHiddenByFog_LeavesNoHaze()
        {
            _unitHaze.Initialize();
            _fog.IsHiddenByFog = true;

            _events.Raise(Profile(Vector3.one), _muzzle);

            Assert.That(_haze.Attempts, Is.Zero);
        }

        [Test]
        public void LateDispose_StopsListening()
        {
            _unitHaze.Initialize();
            _unitHaze.LateDispose();

            _events.Raise(Profile(Vector3.one), _muzzle);

            Assert.That(_haze.Attempts, Is.Zero);
        }

        private static WeaponProfile Profile(Vector3 size) => new WeaponProfile(TestWeapons.LASER, "Test",
            TestWeaponFamilies.LASER, TestDamageTypes.LASER, 1f, 1, 1f, 1f, 100f, false, false, null, 100f, Color.white, size,
            false, false, default, default, 0f);

        private sealed class FireEvents : IWeaponFireEvents
        {
            public event Action<WeaponProfile, Transform, float> ShotEmitted { add { } remove { } }

            public event Action<WeaponProfile, Transform, Vector3> MainBatterySalvoStarted;

            public void Raise(WeaponProfile profile, Transform muzzle) =>
                MainBatterySalvoStarted?.Invoke(profile, muzzle, muzzle.position + Vector3.forward);
        }

        // The real service needs a camera and a live particle system.
        private sealed class Haze : IFiringHaze
        {
            public List<(Vector3 Position, float Diameter)> Puffs { get; } = new List<(Vector3, float)>();
            public bool Accepts { get; set; } = true;
            public int Attempts { get; private set; }

            public bool TryPuff(Vector3 position, float diameter)
            {
                Attempts++;
                if (Accepts)
                {
                    Puffs.Add((position, diameter));
                }

                return Accepts;
            }
        }

        private sealed class Fog : IFogVisibilityFacade
        {
            public event Action<bool> VisibilityChanged { add { } remove { } }

            public bool IsHiddenByFog { get; set; }
        }
    }
}
