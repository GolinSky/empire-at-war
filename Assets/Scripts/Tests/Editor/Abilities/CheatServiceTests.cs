using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Services.Cheats;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Abilities")]
    public sealed class CheatServiceTests
    {
        private EconomyData _economyData;
        private ReinforcementData _reinforcementData;
        private EconomyModel _economyModel;
        private ReinforcementModel _reinforcementModel;
        private SuperWeaponModel _superWeaponModel;
        private CheatService _cheatService;

        [SetUp]
        public void SetUp()
        {
            _economyData = ScriptableObject.CreateInstance<EconomyData>();
            _reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            _economyModel = new EconomyModel(_economyData, 100f);
            _reinforcementModel = new ReinforcementModel(_reinforcementData);
            _superWeaponModel = new SuperWeaponModel();
            _cheatService = new CheatService(
                economyModel: _economyModel,
                reinforcementModel: _reinforcementModel,
                shipFactory: new ShipFactory(null, null, null, null, null, null, null, null),
                shipSpawnPoints: new NoShipSpawnPoints(),
                entityLocator: new EmptyEntityLocator(),
                superWeaponModel: _superWeaponModel,
                rangeDebugModel: new RangeDebugModel(),
                selectionService: null,
                navigation: null,
                rangeCircleFactory: null,
                owner: TestPlayers.CreateDuel().Get(TestPlayers.Human));
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_economyData);
            UnityEngine.Object.DestroyImmediate(_reinforcementData);
        }

        [Test]
        public void AddMoney_PositiveAmount_UpdatesEconomy()
        {
            _cheatService.AddMoney(250f);

            Assert.That(_economyModel.Money, Is.EqualTo(350f));
        }

        [Test]
        public void AddMoney_NonPositiveAmount_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _cheatService.AddMoney(0f));
        }

        [Test]
        public void AddShipReinforcement_NotifiesReinforcementModel()
        {
            FactionData factionData = new FactionData();
            ShipUnitRequest request = new ShipUnitRequest(factionData, ShipType.Venator);
            UnitRequest addedRequest = null;
            _reinforcementModel.OnReinforcementAdded += added => addedRequest = added;

            _cheatService.AddShipReinforcement(request);

            Assert.That(addedRequest, Is.SameAs(request));
            Assert.That(addedRequest.FactionData, Is.SameAs(factionData));
        }

        [Test]
        public void ForceSpawnShipAtDefaultZone_WithoutOwnedZone_ReturnsFalse()
        {
            ShipUnitRequest request = new ShipUnitRequest(new FactionData(), ShipType.Venator);

            bool spawned = _cheatService.ForceSpawnShipAtDefaultZone(request);

            Assert.That(spawned, Is.False);
        }

        [Test]
        public void GrantSuperWeapon_MakesWeaponReady()
        {
            bool granted = _cheatService.GrantSuperWeapon(SuperWeaponType.IonCannon);

            Assert.That(granted, Is.True);
            Assert.That(_superWeaponModel.GetState(SuperWeaponType.IonCannon),
                Is.EqualTo(SuperWeaponState.Ready));
        }

        [Test]
        public void GrantSuperWeapon_WhileCharging_LeavesChargeAlone()
        {
            _superWeaponModel.StartCharging(SuperWeaponType.PlasmaCannon);

            bool granted = _cheatService.GrantSuperWeapon(SuperWeaponType.PlasmaCannon);

            Assert.That(granted, Is.False);
            Assert.That(_superWeaponModel.GetState(SuperWeaponType.PlasmaCannon),
                Is.EqualTo(SuperWeaponState.Charging));
        }

        private sealed class NoShipSpawnPoints : IShipSpawnPoints
        {
            public bool TryGetSpawnPositionNearUnits(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
                Vector3 awayFrom, ShipLandingFacing facing, out Vector3 position, out ForwardSpawnAttempt attempt)
            {
                attempt = new ForwardSpawnAttempt { UnitIndex = -1 };
                position = default;
                return false;
            }

            public float GetHullRadius(ShipType shipType) => 0f;

            public Quaternion GetLandingRotation(PlayerId owner, Vector3 position, ShipLandingFacing facing,
                out Vector3? faceAt)
            {
                faceAt = null;
                return Quaternion.identity;
            }

            public bool TryGetRandomSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position)
            {
                position = default;
                return false;
            }

            public bool TryGetSpawnPositionNear(PlayerId owner, ShipType shipType, Vector3 target,
                ShipLandingFacing facing, out Vector3 position) =>
                TryGetRandomSpawnPosition(owner, shipType, facing, out position);

            public bool TryGetDefaultZoneSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position)
            {
                position = default;
                return false;
            }

            public bool TryGetStationSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position)
            {
                position = default;
                return false;
            }

            public void ReserveDefenseLanding(object token, PlayerId owner, ShipType shipType, Vector3 position,
                ShipLandingFacing facing) { }
            public void ReleaseDefenseLanding(object token) { }

            public bool TryGetRearSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, bool requireThreatSafety, ShipLandingFacing facing,
                out Vector3 position) =>
                TryGetDefaultZoneSpawnPosition(owner, shipType, facing, out position);

            public bool TryGetWideDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position) =>
                TryGetDefaultZoneSpawnPosition(owner, shipType, facing, out position);
        }

        private sealed class EmptyEntityLocator : IEntityLocator
        {
            public event Action<IEntity> EntityAdded { add { } remove { } }

            public event Action<IEntity> EntityRemoved { add { } remove { } }

            public Dictionary<long, IEntity>.ValueCollection Entities { get; } = new Dictionary<long, IEntity>().Values;

            public void AddEntity(IEntity entity) { }

            public void RemoveEntity(IEntity entity) { }

            public IEntity GetEntity(long entityId) => throw new NotImplementedException();

            public bool TryGetEntity(long entityId, out IEntity entity) =>
                throw new NotImplementedException();
        }
    }
}
