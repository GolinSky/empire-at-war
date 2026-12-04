using EmpireAtWar.Battle.Combat;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class FighterCoordinationAbility : ICompletableShipAbility, IReplicaPersistentShipAbility
    {
        private readonly IEntityLocator _entities;
        private readonly FighterCoordinationSettings _settings;
        private readonly IPlayerRelations _relations;
        private readonly List<CombatModifiers> _affected = new List<CombatModifiers>();
        private IHardPointTarget _commandArray;
        private CombatModifiers _casterModifiers;

        public bool IsComplete => _commandArray.IsDestroyed || _casterModifiers.AbilitiesSuppressed;

        public FighterCoordinationAbility(IEntityLocator entities, FighterCoordinationSettings settings,
            IPlayerRelations relations)
        {
            _entities = entities;
            _settings = settings;
            _relations = relations;
        }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            HardPointType subsystem = _settings.RequiredSubsystem;
            _commandArray = caster.Health.GetShipUnits(subsystem)
                .First(point => point.HardPointType == subsystem && !point.IsDestroyed);
            _casterModifiers = caster.Modifiers;
            foreach (IEntity entity in _entities.Entities)
            {
                if (!_relations.IsAllied(caster.Entity.Owner, entity.Owner) || entity.Status.IsDestroyed ||
                    !entity.TryGetFacade(out IUnitTypeFacade unit) || !unit.UnitTypeId.IsSquadron)
                    continue;

                var transform = entity.GetFacade<IEntityTransformFacade>();
                if (PlanarGeometry.Distance(caster.WorldPosition, transform.Transform.position) > _settings.CommandRadius)
                    continue;

                var modifiers = entity.GetFacade<ICombatModifiersFacade>().Modifiers;
                modifiers.AddFighterCoordination(_settings.SpeedMultiplier, _settings.AccuracyMultiplier);
                _affected.Add(modifiers);
            }
        }

        public void Stop()
        {
            foreach (CombatModifiers modifiers in _affected)
            {
                modifiers.RemoveFighterCoordination();
            }
            _affected.Clear();
        }
    }
}
