using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    public sealed class MiningFacilityFacade : IMiningFacilityFacade
    {
        private readonly MiningFacility _facility;
        private readonly MiningFacilityIncome _model;
        private readonly IFactionResearchModelObserver _research;

        public MiningFacilityFacade(MiningFacility facility, MiningFacilityIncome model,
            IFactionResearchModelObserver research)
        {
            _facility = facility;
            _model = model;
            _research = research;
        }

        public float GrossIncome => _facility.IsConstructing ? 0f : _model.BaseIncome * _research.IncomeMultiplier;

        public float BaseIncome => _model.BaseIncome;
    }
}
