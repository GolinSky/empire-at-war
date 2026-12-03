using EmpireAtWar.Entities.Units;

namespace EmpireAtWar.Battle.Combat
{
    public interface IArtilleryCapability
    {
        int ArtilleryRevision { get; }
        float GetArtilleryRange(ShipClass targetClass);
    }
}
