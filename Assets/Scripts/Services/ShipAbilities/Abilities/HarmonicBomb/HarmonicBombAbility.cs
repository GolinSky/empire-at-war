using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class HarmonicBombAbility : IShipAbility
    {
        private readonly HarmonicBombService _bombs;
        private readonly HarmonicBombSettings _settings;

        public HarmonicBombAbility(HarmonicBombService bombs, HarmonicBombSettings settings)
        {
            _bombs = bombs;
            _settings = settings;
        }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) =>
            _bombs.Drop(caster.Entity.Owner, caster.WorldPosition, definition.Duration, _settings);
    }
}
