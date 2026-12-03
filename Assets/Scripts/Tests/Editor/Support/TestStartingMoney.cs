using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Skirmish credit range built by tests (5000–30000, default 12000), independent of the shipped asset.</summary>
    public sealed class TestStartingMoney : IStartingMoneyData
    {
        public static readonly TestStartingMoney Default = new TestStartingMoney();

        public float MinStartingMoney => 5000f;
        public float MaxStartingMoney => 30000f;
        public float DefaultStartingMoney => 12000f;
    }
}
