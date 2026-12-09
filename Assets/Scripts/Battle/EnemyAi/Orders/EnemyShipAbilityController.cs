using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// AI ship abilities: every AI caster runs the same <see cref="AutoPowerDecider"/> the player's auto-power uses,
    /// auto-power roles and auto-use rules alike, at the auto-power pace. Difficulty does not change ability use. The
    /// one AI input is <see cref="IEnemyHiddenShips"/>: the stealth scout's Cloak role fires whenever hostiles are near.
    /// </summary>
    public sealed class EnemyShipAbilityController : ITickable
    {
        // Casters are worked through a few per frame, so one decision never lands in a single frame.
        private const int CASTERS_PER_TICK = 4;

        private readonly IEntityLocator _entities;
        private readonly SimulationModel _simulation;

        private readonly PlayerSlot _owner;
        private readonly AutoPowerDecider _decider;
        private readonly AutoPowerTuning _tuning;
        private readonly IEnemyHiddenShips _hiddenShips;
        // The caster's entity is kept beside its facade: the facade resolves its entity through the locator,
        // which throws once the unit has left the battle.
        private readonly List<(IEntity Entity, IAbilityCasterFacade Caster)> _casters =
            new List<(IEntity, IAbilityCasterFacade)>();
        private int _nextCaster;

        private float _now;
        private float _timeLeft;
        private bool _hasDecided;

        public EnemyShipAbilityController(IEntityLocator entities, ShipAbilityService shipAbilityService,
            PlayerSlot owner, ShipAbilityAutoUse autoUse, AutoPowerCombatSnapshot combat,
            AbilityTargetCoordinator targets, ShipAbilityCatalog catalog, IEnemyHiddenShips hiddenShips,
            SimulationModel simulation = null)
        {
            _owner = owner;
            _hiddenShips = hiddenShips;
            _entities = entities;
            _simulation = simulation;
            _tuning = catalog.AutoPower;
            // The AI runs on the host: its abilities start and end directly instead of being requested.
            _decider = new AutoPowerDecider(shipAbilityService, combat, targets, autoUse, _tuning, shipAbilityService.TryActivate,
                shipAbilityService.TryOwnerCancel);
        }

        public void Tick()
        {
            if (_simulation != null && !_simulation.Setup.UseAbilities)
            {
                return;
            }

            _now += Time.deltaTime;
            _timeLeft -= Time.deltaTime;
            // A round ends only after its last caster was checked: at 4x speed the interval passes in a few frames,
            // and restarting then would check only the first casters of the list for ever.
            if (_timeLeft <= 0f && _nextCaster >= _casters.Count)
            {
                StartDecision();
            }

            UseNextCasters();
        }

        private void StartDecision()
        {
            _timeLeft = _tuning.DecisionInterval;
            if (!_hasDecided)
            {
                _hasDecided = true;
                _timeLeft += EnemyAiStagger.Offset(_owner.Id, _tuning.DecisionInterval);
            }

            // Abilities can bring units into the battle (fighter reinforcements), which changes the entity
            // collection, so casters are collected before any ability is used.
            _casters.Clear();
            _nextCaster = 0;
            foreach (IEntity entity in _entities.Entities)
            {
                if (!entity.Status.IsDestroyed && entity.Owner == _owner.Id &&
                    entity.TryGetFacade(out IAbilityCasterFacade caster))
                {
                    _casters.Add((entity, caster));
                }
            }

            _decider.Capture();
        }

        private void UseNextCasters()
        {
            int end = Mathf.Min(_nextCaster + CASTERS_PER_TICK, _casters.Count);
            for (; _nextCaster < end; _nextCaster++)
            {
                (IEntity entity, IAbilityCasterFacade caster) = _casters[_nextCaster];
                if (!_entities.TryGetEntity(entity.Id, out IEntity current) ||
                    !ReferenceEquals(current, entity) || entity.Status.IsDestroyed)
                {
                    _decider.Remove(entity.Id);
                    continue;
                }
                entity.TryGetFacade(out IShipAutoPowerFacade automation);
                // P6: the stealth scout cloaks whenever hostiles are near, not only when cornered.
                _decider.Check(entity, caster, automation, _now, _hiddenShips.StaysHidden(entity.Id));
            }
        }
    }
}
