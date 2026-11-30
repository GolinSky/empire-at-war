namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
{
    /// <summary>Read-only speed breakdown of one ship for network speed telemetry. Not used by gameplay.</summary>
    public interface IShipSpeedFacade : IEntityFacade
    {
        ShipSpeedSample SpeedSample { get; }
    }
}
