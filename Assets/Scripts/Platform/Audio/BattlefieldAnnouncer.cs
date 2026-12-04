using EmpireAtWar.Battle.Vision;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Camera;
using UnityEngine;

namespace EmpireAtWar.Platform.Audio
{
    /// <summary>Announces what happens on the battlefield: local losses seen on camera, attacks on stations and mines,
    /// station upgrades of the production host and enemies, and enemy fleets revealed after a quiet period.</summary>
    public sealed class BattlefieldAnnouncer : IInitializable, ITickable, ILateDisposable
    {
        private const float DAMAGE_COOLDOWN = 20f;
        private const float LOSS_COOLDOWN = AnnouncementCooldowns.LOSS;
        private const float LOSS_VISIBILITY_MEMORY = 5f;
        private const float FLEET_QUIET_PERIOD = 20f;
        private readonly FactionAnnouncer _announcer;
        private readonly EconomyAnnouncer _economy;
        private readonly ILocalPlayer _local;
        private readonly IProductionAccess _production;
        private readonly IEntityLocator _entities;
        private readonly ICameraService _camera;
        private readonly BattleClock _clock;
        private readonly Dictionary<IEntity, EntitySubscription> _subscriptions = new();
        private readonly HashSet<IEntity> _visibleEnemies = new();
        private float _fleetQuietSince = float.NegativeInfinity;

        public BattlefieldAnnouncer(FactionAnnouncer announcer, EconomyAnnouncer economy, ILocalPlayer local,
            IProductionAccess production, IEntityLocator entities, ICameraService camera, BattleClock clock)
        {
            _announcer = announcer;
            _economy = economy;
            _local = local;
            _production = production;
            _entities = entities;
            _camera = camera;
            _clock = clock;
        }

        public void Initialize()
        {
            _entities.EntityAdded += HandleEntityAdded;
            _entities.EntityRemoved += HandleEntityRemoved;
            foreach (IEntity entity in _entities.Entities) HandleEntityAdded(entity);
        }

        public void Tick()
        {
            if (_announcer.IsEnded) return;
            foreach (EntitySubscription subscription in _subscriptions.Values)
                if (subscription.Health != null && !subscription.Health.IsDestroyed && IsOnCamera(subscription))
                    subscription.LastSeenAt = Time.unscaledTime;
        }

        private bool IsOnCamera(EntitySubscription subscription)
        {
            if (subscription.Fog.IsHiddenByFog) return false;
            Vector3 viewport = _camera.WorldToViewportPoint(subscription.Transform.position);
            return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f &&
                viewport.y >= 0f && viewport.y <= 1f;
        }

        private bool WasRecentlyOnCamera(IEntity entity, float now)
        {
            return _subscriptions.TryGetValue(entity, out EntitySubscription subscription) &&
                (IsOnCamera(subscription) || now - subscription.LastSeenAt <= LOSS_VISIBILITY_MEMORY);
        }

        private void HandleEntityAdded(IEntity entity)
        {
            bool station = entity.TryGetFacade(out IStationLevelFacade level);
            bool mine = entity.TryGetFacade(out IMiningFacilityFacade mining);
            bool ship = entity.TryGetFacade(out IUnitTypeFacade unit) && unit.UnitTypeId.IsShip;
            bool hostile = _local.IsHostile(entity.Owner);
            if (!station && !mine && !(ship && (hostile || entity.Owner == _local.Id))) return;
            var subscription = new EntitySubscription();
            if (ship && entity.Owner == _local.Id)
            {
                subscription.Transform = entity.GetFacade<IEntityTransformFacade>().Transform;
                subscription.Fog = entity.GetFacade<IFogVisibilityFacade>();
                if (IsOnCamera(subscription)) subscription.LastSeenAt = Time.unscaledTime;
                subscription.Health = entity.Health();
                subscription.Destroyed = () =>
                {
                    if (WasRecentlyOnCamera(entity, Time.unscaledTime))
                        _announcer.Announce(_announcer.Clips.UnitDestroyed, AnnouncementPriority.Notification, LOSS_COOLDOWN);
                };
                subscription.Health.OnDestroy += subscription.Destroyed;
            }
            if (station)
            {
                subscription.Level = level;
                subscription.LevelChanged = newLevel =>
                {
                    if (entity.Owner == _production.ProductionHost && entity.Owner != _local.Id) _economy.AnnounceStationUpgrade(newLevel);
                    else if (_local.IsHostile(entity.Owner)) _announcer.Announce(_announcer.Clips.EnemyStationUpgraded, AnnouncementPriority.Notification);
                };
                level.LevelUpgraded += subscription.LevelChanged;
            }
            if ((station || mine) && entity.Owner == _local.Id)
            {
                subscription.Damage = entity.GetFacade<IDamageObserverFacade>();
                subscription.Damaged = () =>
                {
                    if (entity.Status.IsDestroyed || Time.unscaledTime < subscription.DamageReadyAt) return;
                    if (_announcer.Announce(station ? _announcer.Clips.StationUnderAttack : _announcer.Clips.MiningUnderAttack, AnnouncementPriority.Warning))
                        subscription.DamageReadyAt = Time.unscaledTime + DAMAGE_COOLDOWN;
                };
                subscription.Damage.Damaged += subscription.Damaged;
            }
            if (hostile && ship && entity.TryGetFacade(out IFogVisibilityFacade fog))
            {
                subscription.Fog = fog;
                if (!fog.IsHiddenByFog) _visibleEnemies.Add(entity);
                subscription.VisibilityChanged = visible => HandleVisibilityChanged(entity, visible);
                fog.VisibilityChanged += subscription.VisibilityChanged;
            }
            _subscriptions.Add(entity, subscription);
        }

        private void HandleVisibilityChanged(IEntity entity, bool visible)
        {
            if (!visible)
            {
                if (_visibleEnemies.Remove(entity) && _visibleEnemies.Count == 0) _fleetQuietSince = _clock.Elapsed;
                return;
            }
            bool first = _visibleEnemies.Count == 0;
            if (_visibleEnemies.Add(entity) && first && _clock.Elapsed - _fleetQuietSince >= FLEET_QUIET_PERIOD)
                _announcer.Announce(_announcer.Clips.EnemyFleetApproaching, AnnouncementPriority.Progress, FLEET_QUIET_PERIOD);
        }

        private void HandleEntityRemoved(IEntity entity)
        {
            if (_subscriptions.Remove(entity, out EntitySubscription subscription)) subscription.Dispose();
            HandleVisibilityChanged(entity, false);
        }

        public void LateDispose()
        {
            _entities.EntityAdded -= HandleEntityAdded;
            _entities.EntityRemoved -= HandleEntityRemoved;
            foreach (EntitySubscription subscription in _subscriptions.Values) subscription.Dispose();
            _subscriptions.Clear();
            _visibleEnemies.Clear();
        }

        private sealed class EntitySubscription : IDisposable
        {
            public IStationLevelFacade Level;
            public Action<int> LevelChanged;
            public IDamageObserverFacade Damage;
            public Action Damaged;
            public float DamageReadyAt;
            public IFogVisibilityFacade Fog;
            public Action<bool> VisibilityChanged;
            public Transform Transform;
            public IHealthModelObserver Health;
            public Action Destroyed;
            public float LastSeenAt = float.NegativeInfinity;

            public void Dispose()
            {
                if (Level != null) Level.LevelUpgraded -= LevelChanged;
                if (Damage != null) Damage.Damaged -= Damaged;
                if (Fog != null) Fog.VisibilityChanged -= VisibilityChanged;
                if (Health != null) Health.OnDestroy -= Destroyed;
            }
        }
    }
}
