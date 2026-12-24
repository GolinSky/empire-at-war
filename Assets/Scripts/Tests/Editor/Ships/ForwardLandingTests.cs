using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Round 6 (G1): hulls fly at per-type heights, so the 3D hull test lets two ship types land on one point. A
    /// forward landing keeps its top-down footprint until the ship has jumped in.
    /// </summary>
    [Category("Ships")]
    public sealed class ForwardLandingTests
    {
        private static readonly Vector3 UNIT = new Vector3(500f, 0f, 500f);

        [Test]
        public void SecondShipOfAnotherTypeDoesNotLandOnTheFirstShipsPoint()
        {
            var spawnPoints = new ShipSpawnPoints(null, null, new OpenRule(), null, null, new EntityLocator(),
                new ClearAtAnyHeight(), new BattleClock(new SkirmishStateModel()), new CenteredSpawnFacing());
            var units = new List<Vector3> { UNIT };

            Assert.That(spawnPoints.TryGetSpawnPositionNearUnits(TestPlayers.Enemy, TestUnits.MUNIFICENT, units,
                Vector3.zero, ShipLandingFacing.Station, out Vector3 first, out _), Is.True);
            Assert.That(spawnPoints.TryGetSpawnPositionNearUnits(TestPlayers.Enemy, TestUnits.RECUSANT, units,
                Vector3.zero, ShipLandingFacing.Station, out Vector3 second, out _), Is.True);

            float planar = new Vector2(first.x - second.x, first.z - second.z).magnitude;
            Assert.That(planar, Is.GreaterThanOrEqualTo(2f * ClearAtAnyHeight.RADIUS));
        }

        [Test]
        public void HullIsTestedWithTheHeadingTheShipLandsWith()
        {
            // Every point is clear only for a hull that faces the enemy from it; the station heading (+Z) is blocked.
            Vector3 enemy = UNIT + new Vector3(2000f, 0f, 0f);
            var clearance = new ClearOnlyFacing(enemy);
            var spawnPoints = new ShipSpawnPoints(null, null, new OpenRule(), null, null, new EntityLocator(),
                clearance, new BattleClock(new SkirmishStateModel()), new CenteredSpawnFacing());
            var units = new List<Vector3> { UNIT };

            Assert.That(spawnPoints.TryGetSpawnPositionNearUnits(TestPlayers.Enemy, TestUnits.MUNIFICENT, units,
                Vector3.zero, ShipLandingFacing.Station, out _, out _), Is.False);
            ShipLandingFacing towardEnemy = ShipLandingFacing.Toward(enemy);
            Assert.That(spawnPoints.TryGetSpawnPositionNearUnits(TestPlayers.Enemy, TestUnits.MUNIFICENT, units,
                Vector3.zero, towardEnemy, out Vector3 position, out _), Is.True);

            Quaternion landing = spawnPoints.GetLandingRotation(TestPlayers.Enemy, position, towardEnemy,
                out Vector3? faceAt);
            Assert.That(Quaternion.Angle(landing, clearance.LastClearRotation), Is.LessThan(0.01f));
            Assert.That(faceAt, Is.EqualTo(enemy));
        }

        /// <summary>Clear only for a hull turned toward one point from where it stands.</summary>
        private sealed class ClearOnlyFacing : IShipSpawnClearance
        {
            private readonly Vector3 _target;

            public ClearOnlyFacing(Vector3 target) => _target = target;

            public Quaternion LastClearRotation { get; private set; }

            public float GetPlanarRadius(ShipType shipType) => 60f;

            public bool IsClear(PlayerId owner, ShipType shipType, Vector3 position) =>
                IsClear(shipType, position, Quaternion.identity);

            public bool IsClear(ShipType shipType, Vector3 position, Quaternion rotation)
            {
                Vector3 toTarget = _target - position;
                toTarget.y = 0f;
                if (Quaternion.Angle(rotation, Quaternion.LookRotation(toTarget)) > 1f)
                {
                    return false;
                }

                LastClearRotation = rotation;
                return true;
            }

            public void ReserveLanding(object ship, PlayerId owner, ShipType shipType, Vector3 position)
            {
            }

            public void ReserveLanding(object ship, ShipType shipType, Vector3 position, Quaternion rotation)
            {
            }

            public void ReleaseLanding(object ship)
            {
            }
        }

        /// <summary>Every point passes the 3D hull test, as two hulls at different heights do.</summary>
        private sealed class ClearAtAnyHeight : IShipSpawnClearance
        {
            public const float RADIUS = 60f;

            public float GetPlanarRadius(ShipType shipType) => RADIUS;

            public bool IsClear(PlayerId owner, ShipType shipType, Vector3 position) => true;

            public bool IsClear(ShipType shipType, Vector3 position, Quaternion rotation) => true;

            public void ReserveLanding(object ship, PlayerId owner, ShipType shipType, Vector3 position)
            {
            }

            public void ReserveLanding(object ship, ShipType shipType, Vector3 position, Quaternion rotation)
            {
            }

            public void ReleaseLanding(object ship)
            {
            }
        }

        private sealed class OpenRule : IReinforcementSpawnRule
        {
            public bool IsOpen(PlayerId team, Vector3 position) => true;

            public bool CanSpawnShip(PlayerId owner, ShipType shipType, Vector3 position) => true;

            public bool CanSpawnShip(PlayerId owner, ShipType shipType, Vector3 position, Quaternion rotation) => true;

            public bool CanLaunchStationDefenseShip(PlayerId owner, ShipType shipType, Vector3 position) => true;

            public bool CanLaunchStationDefenseShip(PlayerId owner, ShipType shipType, Vector3 position,
                Quaternion rotation) => true;

            public bool IsOpenForStructure(PlayerId owner, Vector3 position) => true;

            public bool CanSpawnStructure(PlayerId owner, Vector3 position) => true;
        }
    }
}
