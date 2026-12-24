using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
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
        [Tooltip("The faction's taste per job: multiplies the job's need when the fleet plan picks. 1 is neutral.")]
        [SerializeField] private Doctrine doctrine = new Doctrine();
        [Tooltip("Ship jobs name a ship, wing jobs (BomberStrike, FighterCover) a squadron; the other field stays empty.")]
        [SerializeField] private Row[] entries = Array.Empty<Row>();
        [Tooltip("P6: the faction's cloaked scout ship, bought one at a time outside the jobs. Empty: the faction has none.")]
        [SerializeField] private ShipDefinition stealthScoutShip;

        public FactionType Faction => faction;
        public IFleetTemplates Templates => templates;
        public FleetTemplatesData TemplatesData => templates;
        public IReadOnlyList<FleetJobEntry> Entries => Array.ConvertAll(entries, row => row.ToEntry(name));
        public float GetDoctrine(FleetJob job) => doctrine.Get(job);

        public bool TryGetStealthScout(out ShipType ship)
        {
            bool hasStealthScout = stealthScoutShip != null;
            ship = hasStealthScout ? stealthScoutShip.TypeId.ShipType : default;
            return hasStealthScout;
        }

        [Serializable]
        private sealed class Doctrine
        {
            [SerializeField, Min(0f)] private float anchor = 1f;
            [SerializeField, Min(0f)] private float capitalCarrier = 1f;
            [SerializeField, Min(0f)] private float lightCarrier = 1f;
            [SerializeField, Min(0f)] private float line = 1f;
            [SerializeField, Min(0f)] private float artillery = 1f;
            [SerializeField, Min(0f)] private float screen = 1f;
            [SerializeField, Min(0f)] private float bomberStrike = 1f;
            [SerializeField, Min(0f)] private float fighterCover = 1f;
            [SerializeField, Min(0f)] private float superHeavy = 1f;
            [SerializeField, Min(0f)] private float support = 1f;

            public float Get(FleetJob job) => job switch
            {
                FleetJob.Anchor => anchor,
                FleetJob.CapitalCarrier => capitalCarrier,
                FleetJob.LightCarrier => lightCarrier,
                FleetJob.Line => line,
                FleetJob.Artillery => artillery,
                FleetJob.Screen => screen,
                FleetJob.BomberStrike => bomberStrike,
                FleetJob.FighterCover => fighterCover,
                FleetJob.SuperHeavy => superHeavy,
                FleetJob.Support => support,
                _ => throw new ArgumentOutOfRangeException(nameof(job))
            };
        }

        [Serializable]
        private sealed class Row
        {
            [SerializeField] private FleetJob job;
            [SerializeField] private FleetJobGrade grade;
            [SerializeField] private ShipDefinition shipDefinition;
            [SerializeField] private SquadronDefinition squadronDefinition;

            public FleetJobEntry ToEntry(string assetName)
            {
                bool hasSquadron = squadronDefinition != null;
                if (hasSquadron == (shipDefinition != null) || hasSquadron != job.IsWing())
                {
                    throw new InvalidOperationException(
                        $"{assetName}: a {job} row needs exactly one {(job.IsWing() ? "squadron" : "ship")} and nothing else.");
                }

                return new FleetJobEntry(job, grade, hasSquadron ? squadronDefinition.TypeId : shipDefinition.TypeId);
            }
        }
    }
}
