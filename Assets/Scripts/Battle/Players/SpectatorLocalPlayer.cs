namespace EmpireAtWar.Battle.Players
{
    /// <summary>
    /// The local player of a spectated skirmish: holds no slot, owns nothing and sides with no team, so every
    /// owner reads as an enemy. Faction-styled presentation (ship HUD, analytics) follows the first player, as in a
    /// Battle Simulation.
    /// </summary>
    public sealed class SpectatorLocalPlayer : ILocalPlayer
    {
        public PlayerId Id => PlayerId.None;
        public PlayerSlot Slot { get; }

        public SpectatorLocalPlayer(IPlayerRoster roster)
        {
            Slot = roster.Players[0];
        }

        public bool IsLocal(PlayerId owner) => false;

        public bool IsFriendly(PlayerId owner) => false;

        public bool IsHostile(PlayerId owner) => !owner.IsNone;

        public OwnerRelation GetRelation(PlayerId owner) => owner.IsNone ? OwnerRelation.Neutral : OwnerRelation.Enemy;
    }
}
