namespace EmpireAtWar.Battle.Economy
{
    /// <summary>
    /// A player's station income in its own economy: per station level, raised by station-income research and by a
    /// living second station (<see cref="StationIncome"/>). Owned by the player's production service, which calls
    /// <see cref="Recalculate"/> after a station level change.
    /// </summary>
    public sealed class StationIncomeSource : IIncomeProvider
    {
        private readonly IFactionLevelObserver _level;
        private readonly IFactionResearchModelObserver _research;
        private readonly SecondStationLevelModel _secondStation;
        private readonly IEconomyProvider _economy;

        public float Income => StationIncome.Get(_level.CurrentLevel, _research.StationIncomeMultiplier, _secondStation.IsBuilt);

        public StationIncomeSource(IFactionLevelObserver level, IFactionResearchModelObserver research,
            SecondStationLevelModel secondStation, IEconomyProvider economy)
        {
            _level = level;
            _research = research;
            _secondStation = secondStation;
            _economy = economy;
        }

        public void Register()
        {
            _economy.AddProvider(this);
            _secondStation.BuiltChanged += HandleSecondStationChanged;
        }

        public void Release()
        {
            _economy.RemoveProvider(this);
            _secondStation.BuiltChanged -= HandleSecondStationChanged;
        }

        public void Recalculate() => _economy.RecalculateIncome(this);

        private void HandleSecondStationChanged(bool built) => Recalculate();
    }
}
