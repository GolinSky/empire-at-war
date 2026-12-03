namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Money a player earns per second of battle time from every income source.</summary>
    public interface IIncomeRate
    {
        float IncomePerSecond { get; }
    }
}
