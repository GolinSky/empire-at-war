using System;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ships")]
    public sealed class CarrierDeploymentTests
    {
        [Test]
        public void CarrierHangars_FieldTheirConfiguredSquadrons()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:FactionCatalog").Single()));
            var ships = AssetDatabase.LoadAssetAtPath<ShipsData>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:ShipsData").Single()));
            int carrierCount = 0;
            foreach (FactionDefinition faction in catalog.Factions)
                foreach (var entry in faction.Ships)
                {
                    var data = AssetDatabase.LoadAssetAtPath<ShipData>(
                        AssetDatabase.GUIDToAssetPath(ships.GetShipDataPath(entry.Key)));
                    if (!HangarCapacity.Launches(data)) continue;

                    carrierCount++;
                    string carrier = $"{faction.Key} {UnitKeys.Get(entry.Key)}";
                    foreach (HangarBay bay in data.HangarBays)
                    {
                        Assert.That(faction.Squadrons.ContainsKey(bay.SquadronType), Is.True,
                            $"{carrier}: {UnitKeys.Get(bay.SquadronType)} is outside the faction roster");
                        Assert.That(bay.Reserve, Is.Positive, $"{carrier}: {UnitKeys.Get(bay.SquadronType)} reserve");
                        Assert.That(bay.MaxActive, Is.Positive, $"{carrier}: {UnitKeys.Get(bay.SquadronType)} active slots");
                    }

                    var model = new HangarModel(data);
                    int activeCap = HangarCapacity.MaxLaunched(data);
                    float launchStep = Math.Max(data.HangarInitialDelay,
                        Math.Max(data.HangarLaunchInterval, HangarModel.RELAUNCH_COOLDOWN));
                    for (int launch = 0; launch < activeCap; launch++)
                        Assert.That(model.TryLaunch(launchStep, out _), Is.True, carrier);
                    Assert.That(model.TryLaunch(launchStep, out _), Is.False, carrier);

                    for (int bay = 0; bay < model.BayCount; bay++)
                        while (model.GetActive(bay) > 0)
                            model.SquadronLost(bay);

                    while (model.TryLaunch(launchStep, out int launchedBay))
                        model.SquadronLost(launchedBay);
                    for (int bay = 0; bay < model.BayCount; bay++)
                        Assert.That(model.GetReserve(bay), Is.Zero, $"{carrier}: bay {bay} did not launch all its squadrons");
                }

            Assert.That(carrierCount, Is.Positive);
        }
    }
}
