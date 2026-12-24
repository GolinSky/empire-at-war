using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class LuckyShotAbility : IAdvancingShipAbility, ITargetedShipAbility,
        IShipAbilityInterruptionPolicy, IShipAbilityRemainingTime
    {
        private readonly LuckyShotSettings _settings;
        private readonly IEntityLocator _entities;
        private readonly ImpactEffects _impacts;
        private readonly IVisionService _vision;
        private readonly IMatchSession _session;
        private readonly AbilityEffectPool _effects;
        private IAbilityCasterFacade _caster;
        private IEntity _target;
        private IHardPointTarget _leader;
        private IUnitOrderObserverFacade _orders;
        private ShotEffect _shot;
        private float _remaining;
        private bool _launched;
        private bool _hit;

        public IEntity Target => _target;
        public bool IsComplete { get; private set; }
        public bool SurvivesCasterDeath => _launched;
        public bool SurvivesHazardSuppression => _launched;
        public float RemainingTime
        {
            get
            {
                if (IsComplete || _target.Status.IsDestroyed) return 0f;
                if (_launched) return Mathf.Max(0f, _remaining);
                Vector3 offset = _target.GetFacade<IEntityTransformFacade>().Transform.position - _leader.Position;
                return Mathf.Max(0f, _remaining) +
                    new Vector2(offset.x, offset.z).magnitude / _settings.Projectile.ProjectileSpeed;
            }
        }

        public LuckyShotAbility(LuckyShotSettings settings, IEntityLocator entities, ImpactEffects impacts,
            IVisionService vision, IMatchSession session, AbilityEffectPool effects)
        {
            _settings = settings;
            _effects = effects;
            _entities = entities;
            _impacts = impacts;
            _vision = vision;
            _session = session;
        }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _caster = caster;
            _target = target;
            _leader = caster.Health.GetShipUnits(HardPointType.Any)[0];
            // A live host event can reach a replica after Luke's death was replicated.
            IsComplete = _leader.Id != 0 || _leader.IsDestroyed;
            if (IsComplete) return;
            _remaining = _settings.Windup;
            if (_session.IsAuthority)
            {
                _orders = caster.Entity.GetFacade<IUnitOrderObserverFacade>();
                if (_orders.AttackTarget != target)
                    caster.Entity.GetFacade<IAttackFacade>().Attack(target, Vector3.zero);
            }
        }

        public void Advance(float deltaTime)
        {
            if (IsComplete) return;
            if (!_entities.TryGetEntity(_target.Id, out IEntity current) || current != _target ||
                _target.Status.IsDestroyed || (!_launched &&
                    (_target.IsCloaked() || _leader.IsDestroyed || _caster.Modifiers.AbilitiesSuppressed ||
                        (_session.IsAuthority && _orders.CurrentOrder != UnitOrderType.Attack))))
            {
                IsComplete = true;
                return;
            }

            _remaining -= deltaTime;
            if (_remaining > 0f) return;
            if (!_launched)
            {
                Transform target = _target.GetFacade<IEntityTransformFacade>().Transform;
                _shot = _effects.Get(_settings.Projectile.ShotPrefab);
                _shot.PrepareImpact(_impacts, _target.Health(), KnownDamageTypes.PRECISION_STRIKE,
                    _settings.Damage, _settings.Projectile.Size.x, true);
                _remaining = _shot.Fire(_leader.Transform, target, target, Vector3.zero, _settings.Projectile);
                _launched = true;
                if (_session.IsAuthority)
                    _vision.Reveal(_target.Owner, _caster.Entity.Id, _vision.FiringRevealSeconds);
                return;
            }

            if (_session.IsAuthority)
                _target.GetFacade<IDamageableFacade>().ApplyDamage(_settings.Damage, KnownDamageTypes.PRECISION_STRIKE, 0);
            _hit = true;
            IsComplete = true;
        }

        public void Stop()
        {
            IsComplete = true;
            if (_shot == null) return;
            if (_hit) _effects.ReturnOnCompletion(_shot);
            else _effects.Cancel(_shot);
            _shot = null;
        }
    }
}
