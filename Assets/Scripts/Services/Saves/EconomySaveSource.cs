using EmpireAtWar.Battle.Players;
using EmpireAtWar.Models.Economy;

namespace EmpireAtWar.Services.Saves
{
    public sealed class EconomySaveSource : PlayerSaveSource
    {
        private readonly EconomyModel _economy;

        public EconomySaveSource(PlayerSaveRegistry registry, PlayerSlot owner, EconomyModel economy)
            : base(registry, owner)
        {
            _economy = economy;
        }

        public override void Capture(PlayerSave save) => save.SetMoney(_economy.Money, _economy.IncomeTimeLeft);

        public override void RestoreBeforeUnits(PlayerSave save) => _economy.Restore(save.Money, save.IncomeTimeLeft);
    }
}
