using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Combat
{
    /// <summary>Longest weapon reach of a stationary unit (station, defense platform).</summary>
    public interface IWeaponReachFacade : IEntityFacade
    {
        float WeaponRange { get; }
    }
}
