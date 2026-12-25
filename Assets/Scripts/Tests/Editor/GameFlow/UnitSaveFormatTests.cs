using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Saves;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Pins the saved and networked unit identity. The JSON was written while saves still stored
    /// <see cref="ShipType"/> and <see cref="SquadronType"/>, so old saves must load and new ones must be written
    /// the same way. An id no unit has must be rejected.
    /// </summary>
    [Category("GameFlow")]
    public sealed class UnitSaveFormatTests
    {
        private const int SHIP_ID = 320;
        private const int SQUADRON_ID = 203;
        private const int UNKNOWN_ID = int.MaxValue;

        private const string ORDER_JSON =
            "\"order\":{\"type\":0,\"destination\":{\"x\":0.0,\"y\":0.0,\"z\":0.0},\"offset\":{\"x\":0.0,\"y\":0.0,\"z\":0.0}," +
            "\"hasTarget\":false,\"targetId\":0,\"targetHardPointId\":-1,\"attackMoveGroupId\":\"\",\"waypoints\":[]}";

        private const string NO_HANGAR_JSON = "\"hangar\":{\"reserve\":[],\"cooldown\":0.0,\"launched\":[],\"bays\":[]}";

        private const string SHIP_JSON =
            "{\"id\":42,\"owner\":2,\"isShip\":true,\"shipType\":320,\"squadronType\":0," +
            "\"position\":{\"x\":10.0,\"y\":-20.0,\"z\":30.5}," +
            "\"rotation\":{\"x\":0.0,\"y\":0.6000000238418579,\"z\":0.0,\"w\":0.800000011920929}," +
            "\"health\":{\"hull\":0.5,\"shields\":0.25,\"hardPoints\":[1.0,0.0],\"memberHull\":[],\"memberShields\":[]}," +
            ORDER_JSON + ",\"abilities\":[],\"hasHangar\":false,\"autoPowerDisabled\":true," + NO_HANGAR_JSON + "}";

        private const string SQUADRON_JSON =
            "{\"id\":-8123456789012,\"owner\":1,\"isShip\":false,\"shipType\":0,\"squadronType\":203," +
            "\"position\":{\"x\":1.5,\"y\":2.0,\"z\":-3.0}," +
            "\"rotation\":{\"x\":0.0,\"y\":0.6000000238418579,\"z\":0.0,\"w\":0.800000011920929}," +
            "\"health\":{\"hull\":0.0,\"shields\":0.0,\"hardPoints\":[],\"memberHull\":[1.0,0.5],\"memberShields\":[0.25,0.0]}," +
            ORDER_JSON + ",\"abilities\":[],\"hasHangar\":false,\"autoPowerDisabled\":false," + NO_HANGAR_JSON + "}";

        private const string SURVIVAL_JSON =
            "{\"waveIndex\":3,\"phase\":1,\"preparationTimeLeft\":4.5,\"directorWave\":2," +
            "\"pending\":[{\"isShip\":true,\"shipType\":320,\"squadronType\":0}," +
            "{\"isShip\":false,\"shipType\":0,\"squadronType\":203}],\"spawned\":5,\"settleTime\":1.25}";

        [Test]
        public void Ship_OldJson_LoadsItsIdAndIsWrittenIdentically()
        {
            UnitSave loaded = JsonUtility.FromJson<UnitSave>(SHIP_JSON);

            Assert.That(loaded.UnitType, Is.EqualTo(UnitTypeId.FromShipId(SHIP_ID)));
            Assert.That(JsonUtility.ToJson(loaded), Is.EqualTo(SHIP_JSON));
        }

        [Test]
        public void Ship_Created_IsWrittenInTheOldFormat()
        {
            UnitSave ship = UnitSave.Create(42L, new PlayerId(2), UnitTypeId.FromShipId(SHIP_ID),
                new Vector3(10f, -20f, 30.5f), new Quaternion(0f, 0.6f, 0f, 0.8f),
                UnitHealthSave.ForShip(0.5f, 0.25f, new[] { 1f, 0f }),
                UnitOrderSave.From(new UnitOrderModel())).WithAutoPower(false);

            Assert.That(JsonUtility.ToJson(ship), Is.EqualTo(SHIP_JSON));
        }

        [Test]
        public void Squadron_OldJson_LoadsItsIdAndIsWrittenIdentically()
        {
            UnitSave loaded = JsonUtility.FromJson<UnitSave>(SQUADRON_JSON);

            Assert.That(loaded.UnitType, Is.EqualTo(UnitTypeId.FromSquadronId(SQUADRON_ID)));
            Assert.That(JsonUtility.ToJson(loaded), Is.EqualTo(SQUADRON_JSON));
        }

        [Test]
        public void Squadron_Created_IsWrittenInTheOldFormat()
        {
            UnitSave squadron = UnitSave.Create(-8_123_456_789_012L, new PlayerId(1),
                UnitTypeId.FromSquadronId(SQUADRON_ID), new Vector3(1.5f, 2f, -3f), new Quaternion(0f, 0.6f, 0f, 0.8f),
                UnitHealthSave.ForSquadron(new[] { 1f, 0.5f }, new[] { 0.25f, 0f }),
                UnitOrderSave.From(new UnitOrderModel()));

            Assert.That(JsonUtility.ToJson(squadron), Is.EqualTo(SQUADRON_JSON));
        }

        [Test]
        public void PendingWave_OldJson_LoadsItsIdsAndIsWrittenIdentically()
        {
            SurvivalSave loaded = JsonUtility.FromJson<SurvivalSave>(SURVIVAL_JSON);

            Assert.That(loaded.Pending.Select(pending => pending.UnitType), Is.EqualTo(new[]
            {
                UnitTypeId.FromShipId(SHIP_ID), UnitTypeId.FromSquadronId(SQUADRON_ID)
            }));
            Assert.That(JsonUtility.ToJson(loaded), Is.EqualTo(SURVIVAL_JSON));
        }

        [TestCase(true, "{\"isShip\":true,\"shipType\":320,\"squadronType\":0}")]
        [TestCase(false, "{\"isShip\":false,\"shipType\":0,\"squadronType\":203}")]
        public void UnitType_Created_IsWrittenInTheOldFormat(bool isShip, string json)
        {
            UnitTypeId unit = isShip ? UnitTypeId.FromShipId(SHIP_ID) : UnitTypeId.FromSquadronId(SQUADRON_ID);

            Assert.That(JsonUtility.ToJson(UnitTypeSave.From(unit)), Is.EqualTo(json));
        }

        [Test]
        public void UnitType_IdZero_StaysARealUnit()
        {
            Assert.That(UnitTypeSave.From(UnitTypeId.FromShipId(0)).UnitType, Is.EqualTo(UnitTypeId.FromShipId(0)));
            Assert.That(UnitTypeSave.From(UnitTypeId.FromSquadronId(0)).UnitType,
                Is.EqualTo(UnitTypeId.FromSquadronId(0)));
        }

        [TestCase(BattleLossKind.Ship, SHIP_ID)]
        [TestCase(BattleLossKind.Squadron, SQUADRON_ID)]
        public void Validator_UnknownLossId_IsRejected(BattleLossKind kind, int knownId)
        {
            using CachedAssetService assets = new CachedAssetService(new AddressableHandleLoader());
            BattleSaveValidator validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            BattleSave save = CreateSave(battle);

            save.PlayerLosses = new[] { new BattleUnitLoss(kind, knownId, 1) };
            Assert.DoesNotThrow(() => validator.Validate(save, battle));

            save.PlayerLosses = new[] { new BattleUnitLoss(kind, UNKNOWN_ID, 1) };
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, battle)).Message,
                Does.Contain("invalid or duplicate type"));
        }

        [TestCase(UnitRequestKind.Ship)]
        [TestCase(UnitRequestKind.Squadron)]
        public void Validator_UnknownRequestId_IsRejected(UnitRequestKind kind)
        {
            using CachedAssetService assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            PlayerSave player = PlayerSave.Create(battle.Slots[0].Id);
            player.Production = new[]
            {
                JsonUtility.FromJson<UnitRequestSave>($"{{\"kind\":{(int)kind},\"key\":{UNKNOWN_ID}}}")
            };
            BattleSave save = CreateSave(battle);
            save.Players = new[] { player };

            Assert.That(Assert.Throws<InvalidDataException>(
                    () => new BattleSaveValidator(assets, TestSaveMigrations.Load()).Validate(save, battle)).Message,
                Does.Contain($"Saved production request ({kind}, {UNKNOWN_ID}) is not valid"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Validator_UnknownUnitId_IsRejected(bool isShip)
        {
            using CachedAssetService assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            UnitTypeId unknown = isShip ? UnitTypeId.FromShipId(UNKNOWN_ID) : UnitTypeId.FromSquadronId(UNKNOWN_ID);
            UnitSave unit = UnitSave.Create(1L, battle.Slots[0].Id, unknown, Vector3.zero, Quaternion.identity,
                UnitHealthSave.ForShip(1f, 1f, Array.Empty<float>()), null);

            Assert.That(Assert.Throws<InvalidDataException>(
                    () => new BattleSaveValidator(assets, TestSaveMigrations.Load()).Validate(CreateSave(battle, unit), battle)).Message,
                Does.Contain(UNKNOWN_ID.ToString()));
        }

        private static BattleSave CreateSave(BattleDefinition battle, params UnitSave[] units) => BattleSave.Create(
            BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave, DateTime.UtcNow, 0f, GameSpeed.Normal),
            BattleSetupSave.From(battle), CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), units,
            Array.Empty<StructureSave>());
    }
}
