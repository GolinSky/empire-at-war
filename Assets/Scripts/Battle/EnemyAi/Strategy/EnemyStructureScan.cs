using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Scans of armed structures and repairers around a point that zone, raid and strike planning share.</summary>
    public static class EnemyStructureScan
    {
        /// <summary>
        /// Adds every visible armed hostile structure within <paramref name="reach"/> of <paramref name="center"/> to
        /// <paramref name="defenders"/> and returns how many. Satellites and defend platforms are not units, so
        /// intel never lists them. Each is rated by its platform type's weapon loadout. One seen once stays counted
        /// while it stands (<paramref name="intel"/> remembers it): a zone with known platforms is never rated empty.
        /// </summary>
        public static int AddArmedStructures(ForceComposition defenders, AiWorldSnapshot world, IPlayerRoster roster,
            IVisionService vision, ForceCompositionBuilder forces, HostileIntelModel intel, PlayerId owner,
            Vector3 center, float reach)
        {
            int count = 0;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = world.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (EnemyZoneGeometry.PlanarDistance(entry.Position, center) > reach || !IsArmedHostileStructure(entry, roster, owner))
                {
                    continue;
                }

                if (vision.IsVisible(owner, entry.Entity))
                {
                    intel.RememberStructure(entry.Id);
                }
                else if (!intel.IsStructureKnown(entry.Id))
                {
                    continue;
                }

                forces.AddStructure(defenders, entry.Entity);
                count++;
            }
            return count;
        }

        /// <summary>Adds every living armed structure of the team within <paramref name="reach"/> of <paramref name="center"/>.</summary>
        public static void AddAlliedArmedStructures(ForceComposition force, AiWorldSnapshot world, IPlayerRoster roster,
            ForceCompositionBuilder forces, PlayerId owner, Vector3 center, float reach)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> structures = world.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!roster.IsAllied(owner, entry.Owner) || entry.Entity.Status.IsDestroyed ||
                    !entry.Entity.TryGetFacade(out IStructureKindFacade structure) ||
                    structure.Kind != StructureKind.DefendPlatform ||
                    EnemyZoneGeometry.PlanarDistance(entry.Position, center) > reach)
                {
                    continue;
                }

                forces.AddStructure(force, entry.Entity);
            }
        }

        /// <summary>
        /// Adds the known hostile repairers whose repair radius covers <paramref name="center"/>: they heal the hostile
        /// side of a fight there. Seen once, a repairer stays counted while it stands, like an armed structure.
        /// </summary>
        public static void AddHostileRepairSources(ForceComposition force, AiWorldSnapshot world, IPlayerRoster roster,
            IVisionService vision, HostileIntelModel intel, PlayerId owner, Vector3 center)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> structures = world.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!roster.IsHostile(owner, entry.Owner) || !TryGetRepairerCovering(entry, center, out RepairProfile profile))
                {
                    continue;
                }

                if (vision.IsVisible(owner, entry.Entity))
                {
                    intel.RememberStructure(entry.Id);
                }
                else if (!intel.IsStructureKnown(entry.Id))
                {
                    continue;
                }

                force.AddRepairSource(profile.FractionPerTick / profile.Interval, profile.MaxHealersPerTarget);
            }
        }

        /// <summary>Adds the team's working repairers whose repair radius covers <paramref name="center"/>.</summary>
        public static void AddAlliedRepairSources(ForceComposition force, AiWorldSnapshot world, IPlayerRoster roster,
            PlayerId owner, Vector3 center)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> structures = world.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!roster.IsAllied(owner, entry.Owner) || !TryGetRepairerCovering(entry, center, out RepairProfile profile))
                {
                    continue;
                }

                force.AddRepairSource(profile.FractionPerTick / profile.Interval, profile.MaxHealersPerTarget);
            }
        }

        /// <summary>
        /// A living armed hostile structure in sight, or seen once (<paramref name="intel"/> remembers it): a platform
        /// cannot move, so a bomber strike plans on it out of sight too.
        /// </summary>
        public static bool IsKnownArmedHostileStructure(AiWorldSnapshot.Entry entry, IPlayerRoster roster,
            IVisionService vision, HostileIntelModel intel, PlayerId owner)
        {
            if (!IsArmedHostileStructure(entry, roster, owner))
            {
                return false;
            }

            if (!vision.IsVisible(owner, entry.Entity))
            {
                return intel.IsStructureKnown(entry.Id);
            }

            intel.RememberStructure(entry.Id);
            return true;
        }

        /// <summary>A living, visible hostile satellite or defend platform.</summary>
        public static bool IsArmedHostileStructure(AiWorldSnapshot.Entry entry, IPlayerRoster roster,
            IVisionService vision, PlayerId owner) =>
            IsArmedHostileStructure(entry, roster, owner) && vision.IsVisible(owner, entry.Entity);

        private static bool IsArmedHostileStructure(AiWorldSnapshot.Entry entry, IPlayerRoster roster, PlayerId owner) =>
            roster.IsHostile(owner, entry.Owner) && !entry.Entity.Status.IsDestroyed &&
            entry.Entity.TryGetFacade(out IStructureKindFacade structure) &&
            structure.Kind == StructureKind.DefendPlatform;

        private static bool TryGetRepairerCovering(AiWorldSnapshot.Entry entry, Vector3 center, out RepairProfile profile)
        {
            profile = null;
            if (entry.Entity.Status.IsDestroyed || !entry.Entity.TryGetFacade(out IRepairSourceFacade source) ||
                !source.CanRepair || EnemyZoneGeometry.PlanarDistance(entry.Position, center) > source.Profile.Radius)
            {
                return false;
            }

            profile = source.Profile;
            return true;
        }
    }
}
