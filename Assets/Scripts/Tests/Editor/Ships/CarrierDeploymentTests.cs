using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Models.Factions;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Carrier deployment follows ship size, not faction: ships of the same size class launch the same number of
    /// squadrons at once and hold the same credit value of free squadrons (cheaper squadrons → more of them).
    /// A bigger class never gets less. Ships whose cap is 0 launch nothing by design.
    /// </summary>
    [Category("Ships")]
    public sealed class CarrierDeploymentTests
    {
        // Size classes by population cost (FactionData.UnitCapacity): light, medium, heavy, super.
        private static readonly int[] SIZE_LIMITS = { 5, 10, 20 };

        private sealed class Carrier
        {
            public string Name;
            public int SizeClass;
            public int Launch;
            // Credit value of the whole reserve, and how far whole-squadron rounding can move it.
            public int ReserveValue;
            public float RoundingSlack;
            public List<(int Price, int Reserve)> Bays;
        }

        [Test]
        public void SameSizeCarriers_LaunchTheSameAndHoldTheSameReserveValue_AcrossFactions()
        {
            foreach (IGrouping<int, Carrier> size in Carriers().GroupBy(carrier => carrier.SizeClass))
            {
                Assert.That(size.Select(carrier => carrier.Launch).Distinct().Count(), Is.EqualTo(1),
                    $"size class {size.Key}: " + string.Join(", ", size.Select(c => $"{c.Name} {c.Launch}")));
                foreach (Carrier a in size)
                    foreach (Carrier b in size)
                        Assert.That(System.Math.Abs(a.ReserveValue - b.ReserveValue),
                            Is.LessThanOrEqualTo(a.RoundingSlack + b.RoundingSlack),
                            $"{a.Name} {a.ReserveValue} vs {b.Name} {b.ReserveValue}");
            }
        }

        [Test]
        public void BiggerCarriers_NeverLaunchFewerOrHoldLessValue()
        {
            List<Carrier> carriers = Carriers();
            Assert.That(carriers, Is.Not.Empty);
            foreach (Carrier small in carriers)
                foreach (Carrier big in carriers.Where(carrier => carrier.SizeClass > small.SizeClass))
                {
                    Assert.That(big.Launch, Is.GreaterThanOrEqualTo(small.Launch), $"{big.Name} vs {small.Name}");
                    Assert.That(big.ReserveValue, Is.GreaterThanOrEqualTo(small.ReserveValue),
                        $"{big.Name} vs {small.Name}");
                }
        }

        [Test]
        public void CheaperSquadronBays_HoldAtLeastAsManySquadrons()
        {
            foreach (Carrier carrier in Carriers())
                foreach (var cheap in carrier.Bays)
                    foreach (var pricey in carrier.Bays.Where(bay => bay.Price > cheap.Price))
                        Assert.That(cheap.Reserve, Is.GreaterThanOrEqualTo(pricey.Reserve), carrier.Name);
        }

        private static List<Carrier> Carriers()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:FactionCatalog").Single()));
            var ships = AssetDatabase.LoadAssetAtPath<ShipsData>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:ShipsData").Single()));
            var carriers = new List<Carrier>();
            foreach (FactionDefinition faction in catalog.Factions)
                foreach (var entry in faction.Ships)
                {
                    var data = AssetDatabase.LoadAssetAtPath<ShipData>(
                        AssetDatabase.GUIDToAssetPath(ships.GetShipDataPath(entry.Key)));
                    if (data.HangarBays.Count == 0 || data.HangarMaxActive == 0) continue;
                    int bayActive = data.HangarBays.Sum(bay => bay.MaxActive);
                    List<(int Price, int Reserve)> bays = data.HangarBays
                        .Select((HangarBay bay) => (faction.Squadrons[bay.SquadronType].Price, bay.Reserve)).ToList();
                    carriers.Add(new Carrier
                    {
                        Name = $"{faction.FactionType} {entry.Key}",
                        SizeClass = SIZE_LIMITS.Count(limit => entry.Value.UnitCapacity > limit),
                        Launch = data.HangarMaxActive < 0 ? bayActive : System.Math.Min(bayActive, data.HangarMaxActive),
                        ReserveValue = bays.Sum(bay => bay.Price * bay.Reserve),
                        RoundingSlack = bays.Sum(bay => bay.Price / 2f),
                        Bays = bays,
                    });
                }
            return carriers;
        }
    }
}
