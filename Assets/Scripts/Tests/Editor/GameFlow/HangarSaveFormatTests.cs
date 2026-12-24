using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Pins the saved and networked hangar format. The JSON was written while saves still stored
    /// <see cref="HangarBay"/> itself, so old saves must load and new ones must be written the same way.
    /// </summary>
    [Category("GameFlow")]
    public sealed class HangarSaveFormatTests
    {
        private const string HANGAR_JSON =
            "{\"reserve\":[3,4,6],\"cooldown\":2.5,\"launched\":[{\"squadronId\":77,\"bay\":0}," +
            "{\"squadronId\":-8123456789012,\"bay\":2}],\"bays\":[{\"squadronType\":200,\"reserve\":5,\"maxActive\":2}," +
            "{\"squadronType\":300,\"reserve\":4,\"maxActive\":1},{\"squadronType\":102,\"reserve\":7,\"maxActive\":3}]}";

        private const string UNIT_JSON =
            "{\"id\":42,\"owner\":2,\"isShip\":true,\"shipType\":320,\"squadronType\":0," +
            "\"position\":{\"x\":10.0,\"y\":-20.0,\"z\":30.5}," +
            "\"rotation\":{\"x\":0.0,\"y\":0.6000000238418579,\"z\":0.0,\"w\":0.800000011920929}," +
            "\"health\":{\"hull\":0.5,\"shields\":0.25,\"hardPoints\":[1.0,0.0],\"memberHull\":[],\"memberShields\":[]}," +
            "\"order\":{\"type\":0,\"destination\":{\"x\":0.0,\"y\":0.0,\"z\":0.0},\"offset\":{\"x\":0.0,\"y\":0.0,\"z\":0.0}," +
            "\"hasTarget\":false,\"targetId\":0,\"targetHardPointId\":-1,\"attackMoveGroupId\":\"\",\"waypoints\":[]}," +
            "\"abilities\":[],\"hasHangar\":true,\"autoPowerDisabled\":true,\"hangar\":" + HANGAR_JSON + "}";

        private const string STRUCTURE_JSON =
            "{\"id\":43,\"owner\":1,\"kind\":0,\"type\":2,\"position\":{\"x\":-1.5,\"y\":2.0,\"z\":3.0}," +
            "\"health\":{\"hull\":0.75,\"shields\":0.5,\"hardPoints\":[1.0,0.5],\"memberHull\":[],\"memberShields\":[]}," +
            "\"hasHangar\":true,\"hangar\":" + HANGAR_JSON +
            ",\"constructionProgress\":0.5,\"constructionBuildTime\":12.0,\"yaw\":90.0}";

        private static readonly HangarBay[] BAYS =
        {
            new HangarBay((SquadronType)200, 5, 2),
            new HangarBay((SquadronType)300, 4, 1),
            new HangarBay((SquadronType)102, 7, 3)
        };

        [Test]
        public void Hangar_OldJson_LoadsEveryValueAndIsWrittenIdentically()
        {
            HangarSave loaded = JsonUtility.FromJson<HangarSave>(HANGAR_JSON);

            AssertHangar(loaded);
            Assert.That(JsonUtility.ToJson(loaded), Is.EqualTo(HANGAR_JSON));
        }

        [Test]
        public void Hangar_CreatedFromBays_IsWrittenInTheOldFormat()
        {
            Assert.That(JsonUtility.ToJson(CreateHangar()), Is.EqualTo(HANGAR_JSON));
        }

        [Test]
        public void Unit_OldJson_LoadsItsHangarAndIsWrittenIdentically()
        {
            UnitSave loaded = JsonUtility.FromJson<UnitSave>(UNIT_JSON);

            Assert.That(loaded.Id, Is.EqualTo(42L));
            Assert.That(loaded.Owner, Is.EqualTo(new PlayerId(2)));
            Assert.That(loaded.UnitType, Is.EqualTo(UnitTypeId.Ship((ShipType)320)));
            Assert.That(loaded.AutoPowerEnabled, Is.False);
            AssertHangar(loaded.Hangar);
            Assert.That(JsonUtility.ToJson(loaded), Is.EqualTo(UNIT_JSON));
        }

        [Test]
        public void Unit_WithHangarFromBays_IsWrittenInTheOldFormat()
        {
            UnitSave unit = UnitSave.Create(42L, new PlayerId(2), UnitTypeId.Ship((ShipType)320),
                    new Vector3(10f, -20f, 30.5f), new Quaternion(0f, 0.6f, 0f, 0.8f),
                    UnitHealthSave.ForShip(0.5f, 0.25f, new[] { 1f, 0f }), UnitOrderSave.From(new UnitOrderModel()))
                .WithAutoPower(false)
                .WithHangar(CreateHangar());

            Assert.That(JsonUtility.ToJson(unit), Is.EqualTo(UNIT_JSON));
        }

        [Test]
        public void Structure_OldJson_LoadsItsHangarAndIsWrittenIdentically()
        {
            StructureSave loaded = JsonUtility.FromJson<StructureSave>(STRUCTURE_JSON);

            Assert.That(loaded.Id, Is.EqualTo(43L));
            Assert.That(loaded.Owner, Is.EqualTo(new PlayerId(1)));
            Assert.That(loaded.Kind, Is.EqualTo(StructureKind.SpaceStation));
            Assert.That(loaded.StationFaction, Is.EqualTo((FactionType)2));
            AssertHangar(loaded.Hangar);
            Assert.That(JsonUtility.ToJson(loaded), Is.EqualTo(STRUCTURE_JSON));
        }

        [Test]
        public void Bay_ToSaveAndBack_KeepsEveryField()
        {
            HangarBay restored = HangarBaySave.From(BAYS[0]).ToBay();

            Assert.That(restored.SquadronType, Is.EqualTo(BAYS[0].SquadronType));
            Assert.That(restored.Reserve, Is.EqualTo(BAYS[0].Reserve));
            Assert.That(restored.MaxActive, Is.EqualTo(BAYS[0].MaxActive));
        }

        private static HangarSave CreateHangar() => HangarSave.Create(new[] { 3, 4, 6 }, 2.5f,
            new[] { LaunchedSquadronSave.Create(77L, 0), LaunchedSquadronSave.Create(-8_123_456_789_012L, 2) },
            BAYS.Select(HangarBaySave.From).ToArray());

        private static void AssertHangar(HangarSave hangar)
        {
            Assert.That(hangar.Reserve, Is.EqualTo(new[] { 3, 4, 6 }));
            Assert.That(hangar.Cooldown, Is.EqualTo(2.5f));
            Assert.That(hangar.Launched.Select(launched => launched.SquadronId), Is.EqualTo(new[] { 77L, -8_123_456_789_012L }));
            Assert.That(hangar.Launched.Select(launched => launched.Bay), Is.EqualTo(new[] { 0, 2 }));
            Assert.That(hangar.Bays.Select(bay => bay.ToBay()), Is.EqualTo(BAYS));
        }
    }
}
