namespace EmpireAtWar.Components.Ship.Movement
{
    /// <summary>Movement internals that order telemetry records to explain a ship that reports moving but does not travel.</summary>
    public interface IShipMovementDiagnostics
    {
        /// <summary>Semicolon separated: phase;queuedPlan;inPlanQueue;braking;settling;failedDestination;destX;destZ;speed.</summary>
        string MovementDiagnostics { get; }

        /// <summary>The last hull-spacing settle decision since the previous call, or null.</summary>
        string TakeSettleEvent();

        /// <summary>The last accepted route plan since the previous call (turn side, sweep, hop), or null.</summary>
        string TakePlanEvent();

        /// <summary>The last in-place turn start or mid-turn reversal since the previous call, or null.</summary>
        string TakeTurnEvent();
    }
}
