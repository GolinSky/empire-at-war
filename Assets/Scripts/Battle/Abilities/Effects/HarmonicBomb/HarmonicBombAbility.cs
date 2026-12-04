using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Slave I flies to the drop point that covers the most enemy fighters (re-aimed as they move) and releases the
    /// charge where it is on arrival, when its order changes, or when the flight runs out of time. Online clients
    /// never fly or drop by themselves; they drop where the host's <see cref="Fired"/> says.
    /// </summary>
    public sealed class HarmonicBombAbility : IAdvancingShipAbility, IFiringShipAbility
    {
        // Close enough to the drop point to release, as a share of the blast radius.
        private const float ARRIVAL_RADIUS_FRACTION = 0.15f;
        private const float REAIM_INTERVAL = 0.5f;

        private readonly HarmonicBombService _bombs;
        private readonly HarmonicBombSettings _settings;
        private readonly IMatchSession _session;
        private IAbilityCasterFacade _caster;
        private IMoveFacade _move;
        private IOrderRevisionFacade _orders;
        private Vector3 _dropPoint;
        private int _orderRevision;
        private float _flightTime;
        private float _reaimTimer;
        private bool _dropped;
        private bool _stopped;

        /// <summary>Authority only: the charge left Slave I. Online clients drop it through <see cref="FireReplica"/>.</summary>
        public event Action<ShipAbilityFire> Fired;

        public bool IsComplete => _dropped || _stopped;

        public HarmonicBombAbility(HarmonicBombService bombs, HarmonicBombSettings settings, IMatchSession session)
        {
            _bombs = bombs;
            _settings = settings;
            _session = session;
        }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _caster = caster;
            if (!_session.IsAuthority) return;
            _move = caster.Entity.GetFacade<IMoveFacade>();
            _orders = caster.Entity.GetFacade<IOrderRevisionFacade>();
            _bombs.FindDropPoint(caster.Entity.Owner, caster.WorldPosition, _settings, out _dropPoint);
            FlyToDropPoint();
        }

        public void Advance(float deltaTime)
        {
            if (!_session.IsAuthority || IsComplete) return;
            _flightTime += deltaTime;
            Vector3 position = _caster.WorldPosition;
            float arrival = _settings.Radius * ARRIVAL_RADIUS_FRACTION;
            // Another order (player, AI, or the move ending) or a long chase releases the charge where Slave I is.
            if ((position - _dropPoint).sqrMagnitude <= arrival * arrival || _orders.OrderRevision != _orderRevision ||
                _flightTime >= _settings.MaxFlightTime)
            {
                Drop(position);
                Fired?.Invoke(new ShipAbilityFire(position, Vector3.zero, 0f, 0f));
                return;
            }

            _reaimTimer -= deltaTime;
            if (_reaimTimer > 0f) return;
            if (_bombs.FindDropPoint(_caster.Entity.Owner, position, _settings, out Vector3 point) > 0)
            {
                _dropPoint = point;
                FlyToDropPoint();
            }
            else _reaimTimer = REAIM_INTERVAL;
        }

        public void FireReplica(ShipAbilityFire fire)
        {
            if (!IsComplete) Drop(fire.Origin);
        }

        public void Stop() => _stopped = true;

        private void FlyToDropPoint()
        {
            _move.MoveTo(_dropPoint);
            _orderRevision = _orders.OrderRevision;
            _reaimTimer = REAIM_INTERVAL;
        }

        private void Drop(Vector3 position)
        {
            _dropped = true;
            _bombs.Drop(_caster.Entity.Owner, position, _settings.Fuse, _settings);
        }
    }
}
