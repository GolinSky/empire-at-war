using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Game.Content
{
    /// <summary>
    /// The faction ids that old-save rules and editor tools name in code.
    /// Belongs to this game only: other code reads the catalog, and a new faction needs no entry here.
    /// </summary>
    public static class KnownFactions
    {
        public const FactionType REPUBLIC = (FactionType)0;
        public const FactionType SEPARATIST = (FactionType)1;
        public const FactionType REBELLION = (FactionType)2;
        public const FactionType EMPIRE = (FactionType)3;
        public const FactionType UNDERWORLD = (FactionType)4;
    }
}
