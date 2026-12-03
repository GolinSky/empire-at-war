using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.Ship.Abilities;
using EmpireAtWar.Platform.Diagnostics.Telemetry;
using UnityEngine;

namespace EmpireAtWar.Services.ShipAbilities
{
    /// <summary>
    /// Every build, offline and online (each client decides auto power for its own ships): one CSV row per caster
    /// each time its auto-power outcome or shield gates change, in <c>BattleTelemetry/&lt;scene&gt;_&lt;time&gt;_autopower.csv</c>.
    /// </summary>
    public static class AutoPowerTelemetry
    {
        private const string HEADER = "timeScaledSinceStartup,timeUnscaledSinceStartup,player,entityId,shipClass,reason," +
            "role,ability,hullPct,shieldPct,shieldLoss,canRegenShields,regenBlock,assessed,power,urgent,hostileShip," +
            "hostileNearby,engaged,shieldSlot,shieldSlotTimeLeft,activeAbilities";
        private static readonly Dictionary<long, long> _lastKey = new Dictionary<long, long>();
        private static readonly TelemetryLog _log = new TelemetryLog("_autopower.csv", HEADER, _lastKey.Clear);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() => _log.Install();

        public static void Record(IEntity entity, IAbilityCasterFacade caster, IShipAutoPowerFacade automation,
            AutoPowerReason reason, AutoPowerRole role, ShipAbilityId ability, AutoPowerShieldLoss shieldLoss,
            AutoPowerSituation? situation)
        {
            if (!Application.isPlaying) return;
            float shieldPct = caster.Health.ShieldPercentage;
            bool canRegen = automation != null && automation.CanRegenerateShields;
            bool hostileShip = situation.HasValue && situation.Value.HostileShip;
            // Repeated identical outcomes are skipped; a shield gate crossing (40 %, 60 %) still writes a row.
            int band = shieldPct < 0.4f ? 0 : shieldPct < 0.6f ? 1 : 2;
            long key = (long)reason | (long)role << 8 | (long)ability << 16 | (long)band << 32 | (long)shieldLoss << 34 |
                (canRegen ? 1L << 36 : 0L) | (hostileShip ? 1L << 37 : 0L) | (situation.HasValue ? 1L << 38 : 0L);
            if (_lastKey.TryGetValue(entity.Id, out long last) && last == key) return;
            _lastKey[entity.Id] = key;

            ShipAbilitySlot shieldSlot = null;
            StringBuilder active = new StringBuilder();
            foreach (ShipAbilitySlot slot in caster.Slots)
            {
                if (slot.Definition.AutoPower == AutoPowerRole.Shields) shieldSlot = slot;
                if (slot.State != ShipAbilityState.Active) continue;
                if (active.Length > 0) active.Append(';');
                active.Append(slot.Id);
            }
            AutoPowerSituation s = situation.GetValueOrDefault();
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1:F2},{2},{3},{4},{5},{6},{7},{8:F2},{9:F2},{10},{11},{12},{13},{14},{15},{16},{17},{18},{19},{20:F1},{21}",
                Time.time, Time.unscaledTime, entity.Owner, entity.Id, caster.Health.ShipClass, reason, role, ability,
                caster.Health.HullPercentage, shieldPct, shieldLoss, canRegen ? 1 : 0, RegenBlock(caster, automation),
                situation.HasValue ? 1 : 0, situation.HasValue ? s.Power.ToString() : "",
                situation.HasValue ? (s.Urgent ? "1" : "0") : "", situation.HasValue ? (hostileShip ? "1" : "0") : "",
                situation.HasValue ? (s.HostileNearby ? "1" : "0") : "", situation.HasValue ? (s.Engaged ? "1" : "0") : "",
                shieldSlot == null ? "none" : shieldSlot.State.ToString(), shieldSlot?.TimeLeft ?? 0f, active));
        }

        /// <summary>Forgets a removed caster so a reused id starts a fresh row history.</summary>
        public static void Forget(long entityId)
        {
            _lastKey.Remove(entityId);
        }

        // Why shield regeneration is zero, which keeps a shield boost from being chosen; empty while it regenerates.
        private static string RegenBlock(IAbilityCasterFacade caster, IShipAutoPowerFacade automation)
        {
            if (automation == null) return "noAutoPower";
            if (automation.CanRegenerateShields) return "";
            if (automation.MaxShields <= 0f) return "noShields";
            if (caster.Health.IsLostShieldGenerator) return "generatorLost";
            if (automation.ShieldSuppressed) return "suppressed";
            return "recovering";
        }

    }
}
