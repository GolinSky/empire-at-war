using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Services.ShipAbilities
{
    /// <summary>Settings of an <see cref="AbilityTargetSharing.UntilLethal"/> ability: the damage one cast is expected to deal.</summary>
    public interface IShipAbilityDamageEstimate
    {
        float EstimateDamage(IEntity target);
    }
}
