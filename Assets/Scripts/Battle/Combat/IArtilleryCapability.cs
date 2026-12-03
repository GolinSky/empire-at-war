using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    public interface IArtilleryCapability
    {
        int ArtilleryRevision { get; }
        float GetArtilleryRange(ShipClass targetClass);
    }
}
