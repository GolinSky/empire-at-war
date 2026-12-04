namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    /// <summary>The facility's base income, handed from its installer to the entity and its facade.</summary>
    public sealed class MiningFacilityIncome
    {
        public float BaseIncome { get; }

        public MiningFacilityIncome(float baseIncome)
        {
            BaseIncome = baseIncome;
        }
    }
}
