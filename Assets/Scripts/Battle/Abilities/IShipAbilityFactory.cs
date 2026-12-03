namespace EmpireAtWar.Battle.Abilities
{
    public interface IShipAbilityFactory
    {
        IShipAbility Create(ShipAbilityDefinition definition);
    }
}
