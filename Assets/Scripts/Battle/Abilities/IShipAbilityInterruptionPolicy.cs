namespace EmpireAtWar.Battle.Abilities
{
    public interface IShipAbilityInterruptionPolicy : IShipAbility
    {
        bool SurvivesCasterDeath { get; }
        bool SurvivesHazardSuppression { get; }
    }
}
