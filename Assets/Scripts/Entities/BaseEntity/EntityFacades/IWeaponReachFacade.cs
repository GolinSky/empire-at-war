namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
{
    /// <summary>Longest weapon reach of a stationary unit (station, defense platform).</summary>
    public interface IWeaponReachFacade : IEntityFacade
    {
        float WeaponRange { get; }
    }
}
