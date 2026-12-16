namespace EmpireAtWar.Battle.Combat
{
    /// <summary>What happened when a ready mount tried to fire; counted by the dev-only battle fire log.</summary>
    public enum WeaponFireStep
    {
        /// <summary>Target selection found nothing in range and arc.</summary>
        NoTarget = 0,
        /// <summary>The batched pick was stale (target moved, died or left arc) and was redone on the spot.</summary>
        StaleRetarget = 1,
        /// <summary>The turret had to turn before firing; the log sums the turn seconds.</summary>
        TurnStarted = 2,
        /// <summary>After the turn the target was gone, hidden, out of range or out of arc: no salvo.</summary>
        TurnDropped = 3,
        /// <summary>The mount had a target but did not start a salvo.</summary>
        Refused = 4,
        /// <summary>A salvo started.</summary>
        Started = 5,
    }
}
