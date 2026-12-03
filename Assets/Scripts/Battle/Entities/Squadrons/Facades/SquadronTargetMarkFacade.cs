
namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public sealed class SquadronTargetMarkFacade : ISquadronTargetMarkFacade
    {
        private readonly SquadronIconComponent _icon;

        public SquadronTargetMarkFacade(SquadronIconComponent icon)
        {
            _icon = icon;
        }

        public void PlayAttackMark() => _icon.PlayAttackMark();
    }
}
