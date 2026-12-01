using EmpireAtWar.Components.Squadrons.Icon;

namespace EmpireAtWar.Entities.Squadrons.EntityFacades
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
