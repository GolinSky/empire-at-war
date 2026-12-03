namespace EmpireAtWar.Battle.Abilities
{
    public static class ShipAbilityAutoUseRules
    {
        public static bool HasRule(ShipAbilityDefinition definition) => definition.Settings is IShipAbilityAutoUseRule;
    }
}
