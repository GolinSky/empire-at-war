using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>What one AI wing does in the zone its group works (<see cref="EnemyWingZoneMacro"/>).</summary>
    public enum EnemyWingZoneJob
    {
        /// <summary>Lands on the zone's mining spots, nearest first, and takes them.</summary>
        Capture,
        /// <summary>A bomber on a structure: anti-fighter satellites, then other structures, then mines.</summary>
        Strike,
        /// <summary>A bomber with no structure it beats: the ship fight or a hold (<c>HoldIdleBombers</c>).</summary>
        BomberHold,
        /// <summary>Guards one striking bomber wing of its group.</summary>
        EscortBombers,
        /// <summary>Attacks hostile squadrons in the zone, those attacking own squadrons first.</summary>
        HuntSquadrons
    }

    /// <summary>
    /// The zone macro (user 2026-12-07): the one template every AI wing group follows inside the zone it works,
    /// the center and the outer zones alike.
    /// <list type="number">
    /// <item>Fighters and interceptors land on the zone's mining spots and satellite pads, nearest first, before
    /// they engage anything (mines and satellites are built by production, not here). Bombers sit in group A while
    /// the map has a center, carrier bombers included.</item>
    /// <item>Bombers strike structures: anti-fighter satellites first (most damage to fighters), then the other
    /// structures, then mines.</item>
    /// <item>Fighters guard the striking bombers: in a zone one fighter wing per bomber wing, the rest keep
    /// capturing; a group raiding outside any zone sends every fighter with its bombers.</item>
    /// <item>Once the zone has nothing left to take, interceptors and fighters hunt hostile squadrons there, those
    /// attacking own squadrons first; before that, anti-strikecraft corvettes handle them.</item>
    /// </list>
    /// Anti-strikecraft corvettes and frigates follow the same priority in <c>ShipEngagement.SelectThreat</c>:
    /// squadrons first, those attacking own squadrons before the rest.
    /// </summary>
    public static class EnemyWingZoneMacro
    {
        /// <summary>
        /// The job of one wing. <paramref name="escortsGiven"/> counts the escorts the group already assigned in
        /// this pass; <paramref name="escortsWanted"/> comes from <see cref="EscortsWanted"/>.
        /// </summary>
        public static EnemyWingZoneJob PickJob(ShipClass wingClass, bool bombersStrike, int escortsGiven,
            int escortsWanted, bool hostileSquadronsInZone, bool captureLeft)
        {
            if (wingClass == ShipClass.Bomber)
            {
                return bombersStrike ? EnemyWingZoneJob.Strike : EnemyWingZoneJob.BomberHold;
            }
            // Capture first, then engage: while the zone has a site to take, hostile squadrons are the corvettes' job.
            bool hunts = hostileSquadronsInZone && !captureLeft;
            if (wingClass == ShipClass.Interceptor && hunts)
            {
                return EnemyWingZoneJob.HuntSquadrons;
            }

            if (escortsGiven < escortsWanted)
            {
                return EnemyWingZoneJob.EscortBombers;
            }

            return hunts ? EnemyWingZoneJob.HuntSquadrons : EnemyWingZoneJob.Capture;
        }

        /// <summary>
        /// Escort wings a group's striking bombers take: one per bomber wing inside a zone (the others keep the
        /// zone), every non-bomber wing for a group raiding outside any zone.
        /// </summary>
        public static int EscortsWanted(int strikingBombers, bool groupHasZone) =>
            strikingBombers == 0 ? 0 : groupHasZone ? strikingBombers : int.MaxValue;

        /// <summary>
        /// Bomber target order: structures before mines, then the most damage to fighters, then the nearest.
        /// Negative when <c>first</c> comes first.
        /// </summary>
        public static int CompareStrikeTargets(bool firstIsMine, float firstFighterDps, float firstDistance,
            bool secondIsMine, float secondFighterDps, float secondDistance)
        {
            if (firstIsMine != secondIsMine)
            {
                return firstIsMine ? 1 : -1;
            }

            int byFighterDamage = secondFighterDps.CompareTo(firstFighterDps);
            return byFighterDamage != 0 ? byFighterDamage : firstDistance.CompareTo(secondDistance);
        }

        /// <summary>Hunt target order: a squadron attacking own squadrons first, then the nearest.</summary>
        public static int CompareHuntTargets(bool firstAttacksOwnSquadron, float firstDistance,
            bool secondAttacksOwnSquadron, float secondDistance)
        {
            if (firstAttacksOwnSquadron != secondAttacksOwnSquadron)
            {
                return firstAttacksOwnSquadron ? -1 : 1;
            }

            return firstDistance.CompareTo(secondDistance);
        }
    }
}
