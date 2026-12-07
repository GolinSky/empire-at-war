using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class HostileArmadaTrackerTests
    {
        private static readonly UnitCombatProfile SHIP = CreateProfile();

        private const int CLUSTER_SHIPS = 6;

        [Test]
        public void Update_EachDistantClusterIsItsOwnGroup()
        {
            var ships = new List<Vector3>();
            AddCluster(ships, Vector3.zero, CLUSTER_SHIPS);
            AddCluster(ships, new Vector3(5000f, 0f, 0f), CLUSTER_SHIPS);
            AddCluster(ships, new Vector3(0f, 0f, 5000f), 1);
            var tracker = new HostileArmadaTracker();

            tracker.Update(ships, AddShip, Array.Empty<ArmadaAsset>(), 0f);

            Assert.That(tracker.Armadas.Count, Is.EqualTo(3));
            foreach (HostileArmada armada in tracker.Armadas)
            {
                Assert.That(armada.Strength.UnitCount, Is.EqualTo(armada.Ships));
            }
        }

        [Test]
        public void IsArmada_TwoCapitalsAlwaysCount_SmallShipsTheFleetBeatsTwoToOneDoNot()
        {
            var capitals = new HostileArmada();
            capitals.Strength.Add(CreateProfile(ShipClass.Capital), 100f, 0f, 1f);
            capitals.Strength.Add(CreateProfile(ShipClass.Capital), 100f, 0f, 1f);
            var corvettes = new HostileArmada();
            for (int i = 0; i < CLUSTER_SHIPS; i++)
            {
                corvettes.Strength.Add(SHIP, 100f, 0f, 1f);
            }

            Assert.That(EnemyStrikeRules.IsArmada(capitals, EnemyStrikeRules.OUTMATCH_RATIO * 10f), Is.True);
            Assert.That(EnemyStrikeRules.IsArmada(corvettes, EnemyStrikeRules.OUTMATCH_RATIO * 2f), Is.False);
            Assert.That(EnemyStrikeRules.IsArmada(corvettes, EnemyStrikeRules.OUTMATCH_RATIO * 0.5f), Is.True,
                "A group the fleet does not beat 2 : 1 is an armada whatever its size.");
            var lone = new HostileArmada();
            lone.Strength.Add(CreateProfile(ShipClass.Capital), 100f, 0f, 1f);
            Assert.That(EnemyStrikeRules.IsArmada(lone, EnemyStrikeRules.OUTMATCH_RATIO * 0.5f), Is.False,
                "A lone zone guard never switches on the late-game rules.");
        }

        [Test]
        public void Update_MovingArmadaThreatensTheAssetItHeadsFor()
        {
            var west = new ArmadaAsset(new Vector3(-2500f, 0f, 0f), 0f, ArmadaAssetKind.Station);
            var east = new ArmadaAsset(new Vector3(2500f, 0f, 0f), 0f, ArmadaAssetKind.HeldZone);
            ArmadaAsset[] assets = { west, east };
            var tracker = new HostileArmadaTracker();
            var ships = new List<Vector3>();
            AddCluster(ships, Vector3.zero, CLUSTER_SHIPS);

            tracker.Update(ships, AddShip, assets, 0f);
            Assert.That(tracker.Armadas[0].ThreatensAsset, Is.False, "A fleet standing between two far assets threatens neither.");

            ships.Clear();
            float step = 2f * HostileArmadaTracker.HEADING_SAMPLE_SECONDS * 100f;
            AddCluster(ships, new Vector3(step, 0f, 0f), CLUSTER_SHIPS);
            tracker.Update(ships, AddShip, assets, 2f * HostileArmadaTracker.HEADING_SAMPLE_SECONDS);

            HostileArmada armada = tracker.Armadas[0];
            Assert.That(armada.Velocity.x, Is.GreaterThan(0f));
            Assert.That(armada.AssetKind, Is.EqualTo(ArmadaAssetKind.HeldZone));
            Assert.That(armada.AssetPosition, Is.EqualTo(east.Position));
        }

        // P1b (battle 132426): the armada answer hopped between two armadas; it now holds one armada by id.
        [Test]
        public void Update_AnArmadaKeepsItsIdWhileItMovesAndANewOneGetsAnotherId()
        {
            var tracker = new HostileArmadaTracker();
            var ships = new List<Vector3>();
            AddCluster(ships, Vector3.zero, CLUSTER_SHIPS);
            tracker.Update(ships, AddShip, Array.Empty<ArmadaAsset>(), 0f);
            int first = tracker.Armadas[0].Id;

            ships.Clear();
            AddCluster(ships, Vector3.right * (HostileArmadaTracker.MATCH_DISTANCE * 0.5f), CLUSTER_SHIPS);
            AddCluster(ships, Vector3.left * (HostileArmadaTracker.MATCH_DISTANCE * 4f), CLUSTER_SHIPS);
            tracker.Update(ships, AddShip, Array.Empty<ArmadaAsset>(), 1f);

            Assert.That(tracker.Armadas.Count, Is.EqualTo(2));
            Assert.That(tracker.Armadas[0].Id, Is.EqualTo(first), "The moved armada continues the first one.");
            Assert.That(tracker.Armadas[1].Id, Is.Not.EqualTo(first));
        }

        // P1b (battle 132426): intercept ↔ hold flipped at mobile 1.06–2.09 around the attack ratio.
        [Test]
        public void KeepsIntercept_TheAnswerFlipsOnlyPastTheSwitchMargin()
        {
            const float RATIO = 1.1f;
            float margin = EnemyTargetCommitment.SWITCH_MARGIN;

            Assert.That(EnemyStrikeRules.KeepsIntercept(false, RATIO * (1f + margin * 0.5f), RATIO), Is.False,
                "Just above the ratio a hold does not turn into an intercept.");
            Assert.That(EnemyStrikeRules.KeepsIntercept(false, RATIO * (1f + margin * 1.5f), RATIO), Is.True);
            Assert.That(EnemyStrikeRules.KeepsIntercept(true, RATIO * (1f - margin * 0.5f), RATIO), Is.True,
                "Just below the ratio an intercept goes on.");
            Assert.That(EnemyStrikeRules.KeepsIntercept(true, RATIO * (1f - margin * 1.5f), RATIO), Is.False);
        }

        // P1c F-d (battle 145834): the route to an armada point led through the hostile fleet in between.
        [Test]
        public void IsRouteBlocked_OnlyAFleetNearTheStraightWayBlocksIt()
        {
            const float REACH = HostileArmadaTracker.LINK_RADIUS;
            Vector3 from = Vector3.zero;
            Vector3 to = Vector3.right * (REACH * 6f);

            Assert.That(EnemyStrikeRules.IsRouteBlocked(from, to, new Vector3(REACH * 3f, 0f, REACH * 0.5f), REACH),
                Is.True, "A fleet beside the middle of the way blocks it.");
            Assert.That(EnemyStrikeRules.IsRouteBlocked(from, to, new Vector3(REACH * 3f, 0f, REACH * 2f), REACH),
                Is.False, "A fleet off to the side does not.");
            Assert.That(EnemyStrikeRules.IsRouteBlocked(from, to, Vector3.left * (REACH * 2f), REACH), Is.False,
                "A fleet behind the group does not.");
        }

        private static void AddCluster(List<Vector3> ships, Vector3 center, int count)
        {
            for (int i = 0; i < count; i++)
            {
                ships.Add(center + new Vector3(i * 50f, 0f, 0f));
            }
        }

        private static void AddShip(int index, ForceComposition force) => force.Add(SHIP, 100f, 0f, 1f);

        private static UnitCombatProfile CreateProfile(ShipClass shipClass = ShipClass.Frigate)
        {
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Frigate] = 10f;
            return new UnitCombatProfile(shipClass, 100f, 0f, damage, damage, damage,
                Array.Empty<UnitCombatProfile>());
        }
    }
}
