namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Skirmish starting-credit range offered by the setup screen and the online lobby.</summary>
    public interface IStartingMoneyData
    {
        float MinStartingMoney { get; }
        float MaxStartingMoney { get; }
        float DefaultStartingMoney { get; }
    }
}
