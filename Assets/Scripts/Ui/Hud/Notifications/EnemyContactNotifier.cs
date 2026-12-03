using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Hud.Shared;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Notifications
{
    /// <summary>
    /// Enemy fleet sighted after a quiet period, and other players' station upgrades.
    /// </summary>
    public sealed class EnemyContactNotifier : IInitializable, ILateDisposable
    {
        private const float FLEET_QUIET_PERIOD = 20f;

        private readonly IBattleNotifications _notifications;
        private readonly IEntityLocator _entities;
        private readonly ILocalPlayer _local;
        private readonly StationLevelData _stationLevels;
        private readonly PlayerDisplayNames _names;

        private readonly Dictionary<IEntity, (IStationLevelFacade Level, Action<int> LevelChanged, IFogVisibilityFacade Fog,
            Action<bool> VisibilityChanged)> _watched = new Dictionary<IEntity, (IStationLevelFacade, Action<int>,
            IFogVisibilityFacade, Action<bool>)>();

        private readonly HashSet<IEntity> _visibleEnemies = new HashSet<IEntity>();
        private readonly BattleClock _clock;
        private float _fleetQuietSince = float.NegativeInfinity;

        public EnemyContactNotifier(IBattleNotifications notifications, IEntityLocator entities, ILocalPlayer local,
            StationLevelData stationLevels, PlayerDisplayNames names, BattleClock clock)
        {
            _names = names;
            _clock = clock;
            _notifications = notifications;
            _entities = entities;
            _local = local;
            _stationLevels = stationLevels;
        }

        public void Initialize()
        {
            _entities.EntityAdded += HandleEntityAdded;
            _entities.EntityRemoved += HandleEntityRemoved;
            foreach (IEntity entity in _entities.Entities) HandleEntityAdded(entity);
        }

        public void LateDispose()
        {
            _entities.EntityAdded -= HandleEntityAdded;
            _entities.EntityRemoved -= HandleEntityRemoved;
            foreach (var watch in _watched.Values) Unwatch(watch);
            _watched.Clear();
            _visibleEnemies.Clear();
        }

        private void HandleEntityAdded(IEntity entity)
        {
            bool isStation = entity.TryGetFacade(out IStationLevelFacade level);
            bool isUnit = entity.TryGetFacade(out IUnitTypeFacade unit);
            bool isOwn = _local.IsLocal(entity.Owner);
            bool isHostile = _local.IsHostile(entity.Owner);
            IStationLevelFacade watchedLevel = null;
            Action<int> levelChanged = null;
            IFogVisibilityFacade watchedFog = null;
            Action<bool> visibilityChanged = null;
            if (!isOwn && isStation)
            {
                watchedLevel = level;
                string ownerName = _names.Get(entity.Owner);
                levelChanged = newLevel =>
                    _notifications.Post(BattleNotificationPriority.Tactical,
                        $"{ownerName} station reached level {newLevel}",
                        iconKey: _stationLevels.GetLevelFactionData(newLevel - 1).IconKey);
                level.LevelUpgraded += levelChanged;
            }
            if (isHostile && isUnit && unit.UnitTypeId.IsShip && entity.TryGetFacade(out IFogVisibilityFacade fog))
            {
                watchedFog = fog;
                if (!fog.IsHiddenByFog) _visibleEnemies.Add(entity);
                visibilityChanged = visible => HandleVisibilityChanged(entity, visible);
                fog.VisibilityChanged += visibilityChanged;
            }
            if (watchedLevel == null && watchedFog == null) return;
            _watched.Add(entity, (watchedLevel, levelChanged, watchedFog, visibilityChanged));
        }

        private void HandleVisibilityChanged(IEntity entity, bool visible)
        {
            if (!visible)
            {
                if (_visibleEnemies.Remove(entity) && _visibleEnemies.Count == 0) _fleetQuietSince = _clock.Elapsed;
                return;
            }
            bool isFirst = _visibleEnemies.Count == 0;
            if (_visibleEnemies.Add(entity) && isFirst && _clock.Elapsed - _fleetQuietSince >= FLEET_QUIET_PERIOD)
            {
                _notifications.Post(BattleNotificationPriority.Urgent, "Enemy fleet approaching");
            }
        }

        private void HandleEntityRemoved(IEntity entity)
        {
            if (_watched.Remove(entity, out var watch)) Unwatch(watch);
            HandleVisibilityChanged(entity, false);
        }

        private static void Unwatch((IStationLevelFacade Level, Action<int> LevelChanged, IFogVisibilityFacade Fog,
            Action<bool> VisibilityChanged) watch)
        {
            if (watch.Level != null) watch.Level.LevelUpgraded -= watch.LevelChanged;
            if (watch.Fog != null) watch.Fog.VisibilityChanged -= watch.VisibilityChanged;
        }
    }
}
