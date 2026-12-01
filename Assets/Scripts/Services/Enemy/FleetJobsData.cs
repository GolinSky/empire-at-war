using System;
using System.Collections.Generic;
using EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan;
using EmpireAtWar.Entities.Squadrons;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Mvc;
using UnityEngine;

namespace EmpireAtWar.Services.Enemy
{
    /// <summary>
    /// One faction's AI job list: each unit's job and grade (Quality → Standard → Cheap → LastResort). Hand-made, not
    /// derived from roles. Referenced by the faction definition; the fleet templates are shared by all factions.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(FleetJobsData), menuName = "Data/AI/FleetJobsData")]
    public sealed class FleetJobsData : Data, IFleetJobs
    {
        [SerializeField] private FactionType faction;
        [Tooltip("Units per job and wave of each budget tier, shared by every faction.")]
        [SerializeField] private FleetTemplatesData templates;
        [Tooltip("Ship jobs read the ship type, wing jobs (BomberStrike, FighterCover) the squadron type.")]
        [SerializeField] private Row[] entries = Array.Empty<Row>();

        public FactionType Faction => faction;
        public IFleetTemplates Templates => templates;
        public FleetTemplatesData TemplatesData => templates;
        public IReadOnlyList<FleetJobEntry> Entries => Array.ConvertAll(entries, row => row.ToEntry());

        [Serializable]
        private sealed class Row
        {
            [SerializeField] private FleetJob job;
            [SerializeField] private FleetJobGrade grade;
            [SerializeField] private ShipType ship;
            [SerializeField] private SquadronType squadron;

            public FleetJobEntry ToEntry() => new FleetJobEntry(job, grade,
                job.IsWing() ? UnitTypeId.Squadron(squadron) : UnitTypeId.Ship(ship));
        }
    }
}
