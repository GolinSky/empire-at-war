namespace EmpireAtWar.Entities.BaseEntity.Orders
{
    public enum MovePace : byte
    {
        Formation = 0,
        Loose = 1,
        /// <summary>
        /// G6 (2026-11-30): attack-move in convoy (formation pace) that flies past contacts and fires in passing; it
        /// stops only for a force that blocks the route or near the destination (<see cref="AttackMoveEngagement"/>).
        /// </summary>
        Transit = 2
    }
}
