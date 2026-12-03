using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>Read-only speed breakdown of one ship for network speed telemetry. Not used by gameplay.</summary>
    public interface IShipSpeedFacade : IEntityFacade
    {
        ShipSpeedSample SpeedSample { get; }
    }
}
