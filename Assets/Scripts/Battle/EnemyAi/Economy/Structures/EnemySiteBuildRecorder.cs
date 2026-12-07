using System;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemySiteConstructionController"/>'s telemetry: <c>siteBuild</c> rows for mines, battle asteroids and
    /// satellites, the satellite row, and the idle-pads row (one per change). One per controller; it owns the last
    /// idle-pads key.
    /// </summary>
    internal sealed class EnemySiteBuildRecorder
    {
        private readonly PlayerSlot _owner;
        private string _lastIdlePads;

        internal EnemySiteBuildRecorder(PlayerSlot owner)
        {
            _owner = owner;
        }

        /// <summary>A mine or battle asteroid was ordered on a spot.</summary>
        internal void SpotBuild(SiteFacilityType type, bool built, string reason) =>
            Record(type == SiteFacilityType.Mining ? $"kind=mine;started={built}"
                : $"kind=battleAsteroid;started={built};reason={reason}");

        internal void CenterOpeningMine(bool built) =>
            Record($"kind=mine;started={built};reason=centerOpening");

        internal void CenterOpeningSatellite(bool started, int site) =>
            Record($"kind=satellite;started={started};site={site};reason=centerOpening");

        /// <summary>
        /// Owned empty pads but no satellite chosen: one row per change says how many pads have hostiles on them (no
        /// construction possible there), so a held zone left empty can be explained from a release log (L3).
        /// </summary>
        internal void IdlePads(EnemyDefenseSnapshot snapshot, bool mandatorySatellite)
        {
            int hostilePads = 0;
            foreach (EnemyDefensePad pad in snapshot.Pads)
            {
                if (pad.HasHostiles)
                {
                    hostilePads++;
                }
            }

            string key = $"{snapshot.Pads.Count}/{hostilePads}/{mandatorySatellite}";
            if (snapshot.Pads.Count == 0 || key == _lastIdlePads)
            {
                return;
            }

            _lastIdlePads = key;
            Record(FormattableString.Invariant(
                $"kind=satellite;started=False;reason=noChoice;emptyPads={snapshot.Pads.Count};hostilePads={hostilePads};mandatory={mandatorySatellite};spare={snapshot.Money - snapshot.ProductionReserve:F0}"));
        }

        /// <summary>A second satellite waits for spare money while one is under construction.</summary>
        internal void SatelliteWaiting(EnemyDefenseChoice choice) =>
            Record($"kind=satellite;started=False;site={choice.SiteIndex};reason=oneWaiting");

        internal void SatellitePadChurnWait(EnemyDefenseChoice choice) =>
            Record($"kind=satellite;started=False;site={choice.SiteIndex};reason=padChurnWait");

        internal void SatelliteStarted(EnemyDefenseChoice choice, float money, EnemyDefenseStrategy defense) =>
            EnemyAiTelemetry.RecordSatellite(_owner.Id, _owner.Faction, choice, money, defense.TopChoices);

        internal void SatelliteNotStarted(EnemyDefenseChoice choice) =>
            Record($"kind=satellite;started=False;site={choice.SiteIndex};type={choice.Type}");

        private void Record(string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "siteBuild", details);
    }
}
