using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

namespace EmpireAtWar.Tests.Editor
{
    // A unit's view, reinforcement preview and wreck share their art. Split over two Addressables groups, that art is
    // built into both bundles (three Empire wrecks left in the common group cost 208 MB in December 2026).
    [Category("Core")]
    public sealed class UnitViewBundleOwnershipTests
    {
        private const string UNIT_CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";
        private const string FACTION_CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";
        private const string FACTION_GROUP_SUFFIX = "UnitViews";

        private AddressableAssetSettings _settings;
        private UnitCatalog _units;
        private FactionCatalog _factions;

        [OneTimeSetUp]
        public void LoadAssets()
        {
            _settings = AddressableAssetSettingsDefaultObject.Settings;
            _units = AssetDatabase.LoadAssetAtPath<UnitCatalog>(UNIT_CATALOG_PATH);
            _factions = AssetDatabase.LoadAssetAtPath<FactionCatalog>(FACTION_CATALOG_PATH);
        }

        [Test]
        public void EveryShip_KeepsViewPreviewAndWreckInOneGroup()
        {
            var split = new List<string>();
            foreach (ShipDefinition ship in _units.Ships)
            {
                var groups = new HashSet<string>
                {
                    GroupOf(ship.View.AssetGUID), GroupOf(ship.ReinforcementPreview.AssetGUID)
                };
                UnitWreckData wreck = LoadData(ship).Wreck;
                if (wreck != null) groups.Add(GroupOf(wreck.PrefabKey));
                if (groups.Count > 1) split.Add($"{ship.Key}: {string.Join(", ", groups)}");
            }

            Assert.That(split, Is.Empty, "View, preview and wreck of a ship must share one Addressables group.");
        }

        [Test]
        public void EverySquadron_KeepsViewAndPreviewInOneGroup()
        {
            var split = new List<string>();
            foreach (SquadronDefinition squadron in _units.Squadrons)
            {
                string view = GroupOf(squadron.View.AssetGUID);
                string preview = GroupOf(squadron.ReinforcementPreview.AssetGUID);
                if (view != preview) split.Add($"{squadron.Key}: {view}, {preview}");
            }

            Assert.That(split, Is.Empty, "View and preview of a squadron must share one Addressables group.");
        }

        // A unit that several factions field has no single faction bundle; the common group may hold it.
        [Test]
        public void UnitOfOneFaction_IsInThatFactionsGroup()
        {
            var misplaced = new List<string>();
            foreach (ShipDefinition ship in _units.Ships)
            {
                AddIfMisplaced(misplaced, ship, _factions.Factions
                    .Where(faction => faction.Ships.Keys.Any(type => (int)type == ship.Id)).ToList());
            }

            foreach (SquadronDefinition squadron in _units.Squadrons)
            {
                AddIfMisplaced(misplaced, squadron, _factions.Factions
                    .Where(faction => faction.Squadrons.Keys.Any(type => (int)type == squadron.Id)).ToList());
            }

            Assert.That(misplaced, Is.Empty, "A unit of one faction belongs in that faction's group.");
        }

        private void AddIfMisplaced(List<string> misplaced, UnitDefinition unit, IReadOnlyList<FactionDefinition> owners)
        {
            if (owners.Count != 1) return;
            string group = GroupOf(unit.View.AssetGUID);
            if (group != owners[0].Key + FACTION_GROUP_SUFFIX) misplaced.Add($"{unit.Key}: {group}, faction {owners[0].Key}");
        }

        private string GroupOf(string guid)
        {
            AddressableAssetEntry entry = _settings.FindAssetEntry(guid);
            Assert.That(entry, Is.Not.Null, $"{AssetDatabase.GUIDToAssetPath(guid)} ({guid}) has no Addressables entry.");
            return entry.parentGroup.Name;
        }

        private static ShipData LoadData(ShipDefinition ship) =>
            AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(ship.Data.AssetGUID));
    }
}
