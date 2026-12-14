namespace EmpireAtWar.Battle.Entities
{
    /// <summary>How a unit shows on the minimap; the HUD maps it to its mark. Stations have their own marks.</summary>
    public enum MiniMapKind
    {
        None = 0,
        Ship = 1,
        DefendPlatform = 2,
        MiningFacility = 3,
        TibannaGasStation = 4,
        Squadron = 5,
    }
}
