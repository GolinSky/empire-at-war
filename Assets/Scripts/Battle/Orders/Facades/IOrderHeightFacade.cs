using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// The height a player's click is projected at for this unit: a ship's base height, never its live height with a
    /// height offset (plan Ship_Height_Separation).
    /// </summary>
    public interface IOrderHeightFacade : IEntityFacade
    {
        float OrderHeight { get; }
    }
}
