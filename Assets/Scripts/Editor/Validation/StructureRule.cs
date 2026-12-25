using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Stations, defend platforms and mining facilities load, spawn and have health for every hardpoint.</summary>
    public sealed class StructureRule : IContentRule
    {
        public const string DATA = "structure.data";
        public const string VIEW = "structure.view";
        public const string HARD_POINT_HEALTH = "structure.hardpoint-health";

        public IEnumerable<ContentFinding> Check(ContentAssets content) =>
            content.GetStructures().SelectMany(CheckStructure);

        /// <summary>A structure without a hull budget needs one health row per hardpoint type on its prefab.</summary>
        public static IEnumerable<ContentFinding> CheckHardPointHealth(StructureContent structure)
        {
            if (structure.ComponentData.UsesHullHardPointBudget)
            {
                return Enumerable.Empty<ContentFinding>();
            }

            // Editor-only inspection of a prefab asset, so the lookup is required.
            return structure.View.GetComponentsInChildren<HardPoint>(true).Select(point => point.HardPointType).Distinct()
                .Except(structure.ComponentData.HardPointHealth.Select(row => row.HardPointType))
                .Select(type => ContentFinding.Error(HARD_POINT_HEALTH, structure.DataAsset,
                    $"{structure.Name}: no health row for the {type} hardpoints on {structure.View.name}"));
        }

        private static IEnumerable<ContentFinding> CheckStructure(StructureContent structure)
        {
            List<ContentFinding> findings = new List<ContentFinding>();
            if (structure.DataAsset == null)
            {
                findings.Add(ContentFinding.Error(DATA, null, $"{structure.Name}: its load key finds no data asset"));
            }

            if (structure.View == null)
            {
                findings.Add(ContentFinding.Error(VIEW, null, $"{structure.Name}: its load key finds no view prefab"));
                return findings;
            }

            EntityBindings bindings = structure.View.Bindings;
            if (bindings == null)
            {
                findings.Add(ContentFinding.Error(EntityPrefabContract.COMPONENTS, structure.View,
                    $"{structure.View.name}: the view has no {nameof(EntityBindings)}"));
                return findings;
            }

            findings.AddRange(EntityPrefabContract.CheckComponents(structure.View,
                (nameof(bindings.Selection), bindings.Selection),
                (nameof(bindings.Health), bindings.Health),
                (nameof(bindings.Radar), bindings.Radar),
                (nameof(UnitRenderStateComponent), bindings.Injectables.OfType<UnitRenderStateComponent>())));
            findings.AddRange(EntityPrefabContract.CheckHealthUnits(structure.View.gameObject));
            findings.AddRange(EntityPrefabContract.CheckInjectables(structure.View.gameObject, bindings));
            findings.AddRange(EntityPrefabContract.CheckWeaponMounts(structure.View.gameObject));
            findings.AddRange(EntityPrefabContract.CheckHangar(structure.View.gameObject, bindings, structure.HangarBayCount));
            if (structure.DataAsset != null)
            {
                findings.AddRange(CheckHardPointHealth(structure));
            }

            return findings;
        }
    }
}
