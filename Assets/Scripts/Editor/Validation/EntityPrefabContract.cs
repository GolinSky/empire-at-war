using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>
    /// What a unit or structure view prefab has to wire so that it spawns and every hardpoint can be targeted.
    /// Editor-only inspection of prefabs, so the component lookups are required.
    /// </summary>
    public static class EntityPrefabContract
    {
        public const string COMPONENTS = "prefab.components";
        public const string HEALTH_UNITS = "prefab.health-units";
        public const string INJECTABLES = "prefab.injectables";
        public const string WEAPON_MOUNTS = "prefab.weapon-mounts";
        public const string HANGAR = "prefab.hangar";

        private const string MOUNTS_FIELD = "hardPoints";
        private const string LAUNCH_POINT_FIELD = "launchPoint";
        private const string HANGAR_HARD_POINT_FIELD = "hangarHardPoint";
        private const string BAY_LAUNCH_POINTS_FIELD = "bayLaunchPoints";
        private const string BAY_HARD_POINTS_FIELD = "bayHardPoints";

        /// <summary>Components the installer registers; a missing one fails the spawn.</summary>
        public static IEnumerable<ContentFinding> CheckComponents(EntityView view,
            params (string Name, IEnumerable<Component> Components)[] required)
        {
            foreach ((string name, IEnumerable<Component> components) in required)
            {
                Component[] bound = components.ToArray();
                if (bound.Length == 0 || bound.Any(component => component == null))
                {
                    yield return ContentFinding.Error(COMPONENTS, view, $"{view.name}: EntityBindings has no {name}");
                }
            }
        }

        public static IEnumerable<ContentFinding> CheckHealthUnits(GameObject root)
        {
            HealthComponent[] health = root.GetComponentsInChildren<HealthComponent>(true);
            // Squadrons keep health per fighter and have no HealthComponent.
            if (health.Length == 0)
            {
                yield break;
            }

            HashSet<HardPoint> units = new HashSet<HardPoint>(health.SelectMany(component => component.ShipUnits));
            if (health.Any(component => component.ShipUnits.Any(unit => unit == null)))
            {
                yield return ContentFinding.Error(HEALTH_UNITS, root, $"{root.name}: HealthComponent.ShipUnits has an empty slot");
            }

            foreach (HardPoint point in root.GetComponentsInChildren<HardPoint>(true).Where(point => !units.Contains(point)))
            {
                yield return ContentFinding.Error(HEALTH_UNITS, root,
                    $"{root.name}: {point.HardPointType} {point.name} is missing from HealthComponent.ShipUnits");
            }
        }

        public static IEnumerable<ContentFinding> CheckInjectables(GameObject root, EntityBindings bindings)
        {
            if (bindings.Injectables.Any(injectable => injectable == null))
            {
                yield return ContentFinding.Error(INJECTABLES, root, $"{root.name}: EntityBindings.Injectables has an empty slot");
            }

            HashSet<MonoBehaviour> injectables = new HashSet<MonoBehaviour>(bindings.Injectables);
            foreach (HardPoint point in root.GetComponentsInChildren<HardPoint>(true).Where(point => !injectables.Contains(point)))
            {
                yield return ContentFinding.Error(INJECTABLES, root,
                    $"{root.name}: {point.HardPointType} {point.name} is missing from EntityBindings.Injectables");
            }
        }

        public static IEnumerable<ContentFinding> CheckWeaponMounts(GameObject root)
        {
            foreach (WeaponComponent weapon in root.GetComponentsInChildren<WeaponComponent>(true))
            {
                List<Object> mounts = SerializedRows.References<Object>(weapon, MOUNTS_FIELD);
                for (int index = 0; index < mounts.Count; index++)
                {
                    if (mounts[index] == null)
                    {
                        yield return ContentFinding.Error(WEAPON_MOUNTS, root, $"{root.name}: {weapon.name} mount {index} is empty");
                    }
                }
            }
        }

        /// <summary>Bays in the data and the hangar in the prefab come together. Mirrors HangarComponent.Initialize.</summary>
        public static IEnumerable<ContentFinding> CheckHangar(GameObject root, EntityBindings bindings, int bayCount)
        {
            HangarComponent hangar = bindings.Hangar;
            if (bayCount == 0)
            {
                if (hangar != null || root.GetComponentsInChildren<HangarComponent>(true).Length > 0)
                {
                    yield return Hangar(root, "has a HangarComponent but its data lists no hangar bay");
                }

                foreach (HardPoint point in root.GetComponentsInChildren<HardPoint>(true)
                             .Where(point => point.HardPointType == HardPointType.Hangar))
                {
                    yield return Hangar(root, $"has the Hangar hardpoint {point.name} but its data lists no hangar bay");
                }

                yield break;
            }

            if (hangar == null)
            {
                yield return Hangar(root, $"data lists {bayCount} bays but EntityBindings.Hangar is empty");
                yield break;
            }

            if (SerializedRows.Reference<Object>(hangar, LAUNCH_POINT_FIELD) == null)
            {
                yield return Hangar(root, "hangar launchPoint is empty");
            }

            List<Object> launchPoints = SerializedRows.References<Object>(hangar, BAY_LAUNCH_POINTS_FIELD);
            if (launchPoints.Count != 0 && launchPoints.Count != bayCount)
            {
                yield return Hangar(root, $"{launchPoints.Count} bay launch points for {bayCount} bays");
            }

            if (launchPoints.Any(point => point == null))
            {
                yield return Hangar(root, "a bay launch point is empty");
            }

            HashSet<HardPoint> healthUnits = new HashSet<HardPoint>(bindings.Health.SelectMany(health => health.ShipUnits));
            if (!IsHangarUnit(SerializedRows.Reference<HardPoint>(hangar, HANGAR_HARD_POINT_FIELD), healthUnits))
            {
                yield return Hangar(root, "hangarHardPoint is not a Hangar health unit");
            }

            List<HardPoint> bayHardPoints = SerializedRows.References<HardPoint>(hangar, BAY_HARD_POINTS_FIELD);
            if (bayHardPoints.Count != 0 && bayHardPoints.Count != bayCount)
            {
                yield return Hangar(root, $"{bayHardPoints.Count} bay hardpoints for {bayCount} bays");
            }

            foreach (HardPoint point in bayHardPoints.Where(point => !IsHangarUnit(point, healthUnits)))
            {
                yield return Hangar(root, $"bay hardpoint {(point == null ? "<empty>" : point.name)} is not a Hangar health unit");
            }
        }

        private static bool IsHangarUnit(HardPoint point, HashSet<HardPoint> healthUnits) =>
            point != null && healthUnits.Contains(point) && point.HardPointType == HardPointType.Hangar;

        private static ContentFinding Hangar(GameObject root, string problem) =>
            ContentFinding.Error(HANGAR, root, $"{root.name}: {problem}");
    }
}
