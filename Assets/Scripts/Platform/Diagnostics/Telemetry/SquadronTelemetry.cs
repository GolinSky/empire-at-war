using System.Diagnostics;
using System.Globalization;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Platform.Diagnostics.Telemetry;
using UnityEngine;

namespace EmpireAtWar.Services.Squadrons
{
    /// <summary>
    /// Dev-only squadron and hangar timeline for every player: hangar launches, bay and hangar shutdowns,
    /// squadron losses and periodic squadron order/position samples. Writes
    /// persistentDataPath/BattleTelemetry/&lt;scene&gt;_&lt;time&gt;_squadrons.csv; clock = scaled <c>Time.time</c>.
    /// A launch row links squadron <c>entityId</c> to its <c>carrierId</c>.
    /// </summary>
    public static class SquadronTelemetry
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const string HEADER = "time,kind,player,entityId,unit,order,targetId,engagedId,x,z," +
            "targetDistance,hull,shields,carrierId,bay,reason";
        private static readonly TelemetryLog _log = new TelemetryLog("_squadrons.csv", HEADER);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() => _log.Install();
#endif

        /// <summary>Squadron row: start, sample (the squadron paces its own samples) or destroyed.</summary>
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Squadron(string kind, PlayerId owner, long entityId, string unit, string order,
            long targetId, long engagedId, Vector3 position, float targetDistance, float hull, float shields,
            string reason)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Application.isPlaying) return;
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1},{2},{3},{4},{5},{6},{7},{8:F1},{9:F1},{10:F1},{11:F1},{12:F1},,,\"{13}\"",
                Time.time, kind, owner, entityId, unit, order, targetId, engagedId, position.x, position.z,
                targetDistance, hull, shields, reason.Replace("\"", "\"\"")));
#endif
        }

        /// <summary>Hangar row: launch, bayDisabled, bayEnabled, hangarShutdown, hangarResumed, hangarReleased.</summary>
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Hangar(string kind, PlayerId owner, long carrierId, int bay, long squadronId, string unit,
            Vector3 position, string reason)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Application.isPlaying) return;
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1},{2},{3},{4},,,,{5:F1},{6:F1},,,,{7},{8},\"{9}\"",
                Time.time, kind, owner, squadronId, unit, position.x, position.z, carrierId, bay,
                reason.Replace("\"", "\"\"")));
#endif
        }

    }
}
