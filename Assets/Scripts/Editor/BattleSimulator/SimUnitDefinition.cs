using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Editor.BattleSimulator
{
    public sealed class SimUnitDefinition : IHealthData, ISquadronHealthData
    {
        public string Id;
        public string Name;
        public bool IsSquadron;
        public string Warning = "";
        // The unit's own faction, which owns the faction damage scales.
        public FactionType Faction;
        public float Range;
        public float NavigationRadius;
        // Farthest hardpoint from the ship's center; sizes the attack runs flown at it.
        public float TargetRadius;
        // Squadrons only.
        public SimAttackRuns AttackRuns;
        public float HullRepairPerSecond;
        public ShipClass ShipClass { get; set; }
        public StructureKind? StructureKind;
        public float Hull { get; set; }
        public float Shields { get; set; }
        public float ShieldRegenerateValue { get; set; }
        public float ShieldRegenerateDelay { get; set; }
        public float ShieldRegenFractionPerSecond { get; set; }
        public float MemberHull { get; set; }
        public float MemberShields { get; set; }
        public float LeaderHull { get; set; }
        public float LeaderShields { get; set; }
        public bool ProtectLeaderUntilEscortsLost { get; set; }
        public float LaserShieldDamageMultiplier { get; set; }
        public bool UsesHullHardPointBudget => !IsSquadron;
        public float HardPointBudgetMultiplier { get; set; } = 1f;
        public HardPointHealthBudget HealthBudget { get; set; } = new HardPointHealthBudget();
        IReadOnlyList<HardPointHealth> IHealthData.HardPointHealth => Array.Empty<HardPointHealth>();
        public readonly List<SimHardPointDefinition> HardPoints = new List<SimHardPointDefinition>();
        public readonly List<SimMountDefinition> Mounts = new List<SimMountDefinition>();
    }
}
