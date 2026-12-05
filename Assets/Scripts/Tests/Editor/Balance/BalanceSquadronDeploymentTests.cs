using System;
using System.Linq;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor.Balance;
using NUnit.Framework;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Balance")]
    public sealed class BalanceSquadronDeploymentTests
    {
        [Test]
        public void Carriers_RegisterShipCapAndEveryBayColumn()
        {
            BalanceRegistration inventory = BalanceInventory.Build();
            Assert.That(inventory.Errors, Is.Empty);
            var carriers = inventory.Units.Where(unit => unit.Data is ShipData data && data.HangarBays.Count > 0).ToList();
            Assert.That(carriers, Is.Not.Empty);
            foreach (BalanceUnit unit in carriers)
            {
                var stats = inventory.FieldsFor(unit.Data).Select(field => field.Stat).ToHashSet();
                Assert.That(stats, Does.Contain("HangarMaxActive"), unit.Id);
                for (int bay = 0; bay < ((ShipData)unit.Data).HangarBays.Count; bay++)
                    foreach (string name in new[] { "squadronType", "reserve", "maxActive" })
                        Assert.That(stats, Does.Contain("hangarBays/bay/" + bay + "/" + name), unit.Id);
            }
        }

        [Test]
        public void ShipCap_AllowsMinusOneAndRejectsLower()
        {
            BalanceRegistration inventory = BalanceInventory.Build();
            BalanceField cap = inventory.Fields.Values.First(field => field.Stat == "HangarMaxActive");
            Assert.That(cap.Validate("-1"), Is.Empty);
            Assert.That(cap.Validate("0"), Is.Empty);
            Assert.That(cap.Validate("-2"), Is.Not.Empty);
        }

        [Test]
        public void StationBays_RegisterSquadronTypePerFaction()
        {
            BalanceRegistration inventory = BalanceInventory.Build();
            foreach (BalanceUnit station in inventory.Units.Where(unit => unit.Data is SpaceStationData))
                Assert.That(inventory.FieldsFor(station.Data).Any(field => field.Stat.EndsWith("/squadronType")
                    && field.Users.Any(user => user.Id == station.Id)), Is.True, station.Id);
        }

        [Test]
        public void AddAndRemoveBay_ChangeTheBayCountButNeverEmptyIt()
        {
            ShipData source = (ShipData)BalanceInventory.Build().Units.First(unit => unit.Data is ShipData data && data.HangarBays.Count > 0).Data;
            ShipData data = Object.Instantiate(source);
            try
            {
                int count = data.HangarBays.Count;
                BalanceHangarBays.Add(data);
                Assert.That(data.HangarBays.Count, Is.EqualTo(count + 1));
                Assert.That(data.HangarBays[count].SquadronType, Is.EqualTo(data.HangarBays[count - 1].SquadronType));
                while (data.HangarBays.Count > 1) BalanceHangarBays.Remove(data, data.HangarBays.Count - 1);
                Assert.Throws<InvalidOperationException>(() => BalanceHangarBays.Remove(data, 0));
                Assert.That(data.HangarBays.Count, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void StagedBayValue_BlocksBayCountChanges()
        {
            BalanceRegistration inventory = BalanceInventory.Build();
            BalanceUnit unit = inventory.Units.First(entry => entry.Data is ShipData data && data.HangarBays.Count > 0
                && entry.Components.OfType<HangarComponent>().Any());
            BalanceField reserve = inventory.FieldsFor(unit.Data).First(field => field.Stat == "hangarBays/bay/0/reserve");
            BalanceDraft draft = new BalanceDraft();
            draft.Set(reserve.Snapshot(), "99");
            Assert.That(BalanceHangarBays.BlockReason((ShipData)unit.Data, new[] { unit }, inventory, draft), Is.Not.Empty);
        }
    }
}
