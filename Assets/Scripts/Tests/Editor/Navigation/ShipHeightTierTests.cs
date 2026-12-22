using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Navigation")]
    public sealed class ShipHeightTierTests
    {
        private const string SHIP_DATA_FOLDER = "Assets/Settings/Data/Ship";
        private const string DEEPEST_PAIR = "ExecutorShipData x MandatorShipData";

        // Allow-lists of the overlap guard. They only shrink: a new ship gets a tier it fits in, not an entry here.
        private static readonly string[] _hullsTooThickForTheirTier =
        {
            "ViscountDreadnoughtShipData", "DiamondShipData", "WavecrestShipData"
        };

        // No room for both between the hazard floor and the Deep tier.
        private static readonly string[] _deepestPair = { "ExecutorShipData", "MandatorShipData" };

        [Test]
        public void TierOrder_RunsFromDeepToHighest()
        {
            Assert.That(Enum.GetNames(typeof(ShipHeightTier)), Is.EqualTo(new[]
            {
                "Deep", "Lowest", "Low", "LowMid", "Mid", "HighMid", "High", "Highest"
            }));
            Assert.That((int)ShipHeightTier.Deep, Is.Zero);
        }

        [TestCase("AcclamatorAssaultShipData", ShipHeightTier.High)]
        [TestCase("AcclamatorShipData", ShipHeightTier.High)]
        [TestCase("ArquitensImperialCruiserShipData", ShipHeightTier.Highest)]
        [TestCase("ArquitensShipData", ShipHeightTier.Highest)]
        [TestCase("C9979ShipData", ShipHeightTier.Highest)]
        [TestCase("CaptorShipData", ShipHeightTier.LowMid)]
        [TestCase("CorellianCorvetteShipData", ShipHeightTier.Highest)]
        [TestCase("DispatcherShipData", ShipHeightTier.HighMid)]
        [TestCase("ExecutorShipData", ShipHeightTier.Deep)]
        [TestCase("HeavyDreadnoughtShipData", ShipHeightTier.HighMid)]
        [TestCase("HomeOneShipData", ShipHeightTier.Lowest)]
        [TestCase("ImperatorShipData", ShipHeightTier.Low)]
        [TestCase("ISDIIShipData", ShipHeightTier.Low)]
        [TestCase("ISDIShipData", ShipHeightTier.Low)]
        [TestCase("LucrehulkShipData", ShipHeightTier.Lowest)]
        [TestCase("MalevolenceShipData", ShipHeightTier.Deep)]
        [TestCase("MandatorShipData", ShipHeightTier.Deep)]
        [TestCase("MC75ProfundityShipData", ShipHeightTier.Mid)]
        [TestCase("MC80IndependenceShipData", ShipHeightTier.Lowest)]
        [TestCase("MonCalCruiserShipData", ShipHeightTier.LowMid)]
        [TestCase("MunificentShipData", ShipHeightTier.HighMid)]
        [TestCase("NebulonBShipData", ShipHeightTier.Highest)]
        [TestCase("PatrolFrigateShipData", ShipHeightTier.High)]
        [TestCase("ProvidenceShipData", ShipHeightTier.LowMid)]
        [TestCase("RaiderCorvetteShipData", ShipHeightTier.Highest)]
        [TestCase("RecusantShipData", ShipHeightTier.Mid)]
        [TestCase("ResoluteShipData", ShipHeightTier.LowMid)]
        [TestCase("RothanaShipData", ShipHeightTier.Lowest)]
        [TestCase("StealthCorvetteShipData", ShipHeightTier.Highest)]
        [TestCase("TectorShipData", ShipHeightTier.Low)]
        [TestCase("VenatorShipData", ShipHeightTier.LowMid)]
        [TestCase("VictoryIIShipData", ShipHeightTier.HighMid)]
        [TestCase("VictoryIShipData", ShipHeightTier.HighMid)]
        [TestCase("VictoryShipData", ShipHeightTier.HighMid)]
        public void ShipAsset_PreservesTier(string assetName, ShipHeightTier expectedTier)
        {
            ShipData ship = LoadShips().Single(data => data.name == assetName);
            Assert.That(ship.HeightTier, Is.EqualTo(expectedTier));
        }

        [Test]
        public void EveryShip_FliesAtItsTierHeight()
        {
            foreach (ShipData ship in LoadShips())
            {
                using var shipProperties = new SerializedObject(ship);
                using var tiers = new SerializedObject(shipProperties.FindProperty("heightTiers").objectReferenceValue);
                float tierHeight = tiers.FindProperty(TierField(ship.HeightTier)).floatValue;
                Assert.That(ship.Height, Is.EqualTo(tiers.FindProperty("offset").floatValue + tierHeight), ship.name);
            }
        }

        [Test]
        public void EveryTierAsset_ClimbsFromDeepToHighest()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:ShipHeightTiersData", new[] { SHIP_DATA_FOLDER }))
            {
                ShipHeightTiersData data = AssetDatabase.LoadAssetAtPath<ShipHeightTiersData>(AssetDatabase.GUIDToAssetPath(guid));
                float[] heights = Enum.GetValues(typeof(ShipHeightTier)).Cast<ShipHeightTier>().Select(data.GetHeight).ToArray();
                Assert.That(heights, Is.Ordered.Ascending, data.name);
                Assert.That(heights, Is.Unique, data.name);
            }
        }

        // Ships at different base heights pass over each other: neither avoidance nor destinations separate them.
        [Test]
        public void ShipsAtDifferentHeights_HullSpansDoNotOverlap()
        {
            List<ShipData> ships = LoadShips();
            var unexpected = new List<string>();
            var excused = new HashSet<string>();
            for (int i = 0; i < ships.Count; i++)
            {
                for (int j = i + 1; j < ships.Count; j++)
                {
                    ShipData a = ships[i];
                    ShipData b = ships[j];
                    if (a.Height == b.Height || !Span(a).Overlaps(Span(b))) continue;
                    if (IsExcused(a, b, excused)) continue;
                    unexpected.Add($"{a.name} ({a.HeightTier}) x {b.name} ({b.HeightTier})");
                }
            }

            Assert.That(unexpected, Is.Empty, "Hull spans of ships at different heights overlap.");
            Assert.That(excused, Is.EquivalentTo(_hullsTooThickForTheirTier.Append(DEEPEST_PAIR)),
                "These hulls fit now: remove them from the allow-list.");
        }

        private static bool IsExcused(ShipData a, ShipData b, HashSet<string> excused)
        {
            bool isExcused = false;
            foreach (string name in new[] { a.name, b.name })
            {
                if (!_hullsTooThickForTheirTier.Contains(name)) continue;
                excused.Add(name);
                isExcused = true;
            }

            if (isExcused) return true;
            if (!_deepestPair.Contains(a.name) || !_deepestPair.Contains(b.name)) return false;
            excused.Add(DEEPEST_PAIR);
            return true;
        }

        private static ShipHullSpan Span(ShipData ship) =>
            new ShipHullSpan(ship.Height + ship.HullBottom, ship.Height + ship.HullTop);

        private static string TierField(ShipHeightTier tier) => char.ToLowerInvariant(tier.ToString()[0]) + tier.ToString().Substring(1);

        private static List<ShipData> LoadShips()
        {
            List<ShipData> ships = AssetDatabase.FindAssets("t:ShipData", new[] { SHIP_DATA_FOLDER })
                .Select(guid => AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid))).ToList();
            Assert.That(ships, Is.Not.Empty);
            return ships;
        }

        // Plan Ship_Height_Separation: a ship's height offset moves at this rate; 0 would freeze it.
        [Test]
        public void HeightTierAssets_HaveAPositiveClimbRate()
        {
            string[] guids = AssetDatabase.FindAssets("t:ShipHeightTiersData", new[] { SHIP_DATA_FOLDER });
            Assert.That(guids, Is.Not.Empty);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ShipHeightTiersData data = AssetDatabase.LoadAssetAtPath<ShipHeightTiersData>(path);
                Assert.That(data.ClimbRate, Is.GreaterThan(0f), path);
            }
        }
    }
}
