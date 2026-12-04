using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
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

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            PlayerId owner = caster.Entity.Owner;
            _bombs.FindDropPoint(owner, caster.WorldPosition, _settings, out Vector3 point);
            _bombs.Drop(owner, point, definition.Duration, _settings);
        }
    }
}
