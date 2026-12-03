using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Notifications
{
    /// <summary>
    /// Own station or mining facility under attack, and own station hull critical.
    /// </summary>
    public sealed class StructureAttackNotifier : IInitializable, ILateDisposable
    {
        private const float CRITICAL_HULL = 0.25f;
        private const float CRITICAL_REARM_HULL = 0.5f;

        private readonly IBattleNotifications _notifications;
        private readonly IEntityLocator _entities;
        private readonly ILocalPlayer _local;

        private readonly Dictionary<IEntity, (IDamageObserverFacade Damage, Action Damaged, IHealthModelObserver Health,
            Action HealthChanged)> _watched = new Dictionary<IEntity, (IDamageObserverFacade, Action,
            IHealthModelObserver, Action)>();

        public StructureAttackNotifier(IBattleNotifications notifications, IEntityLocator entities, ILocalPlayer local)
        {
            _notifications = notifications;
            _entities = entities;
            _local = local;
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
        }

        private void HandleEntityAdded(IEntity entity)
        {
            bool isStation = entity.TryGetFacade(out IStationLevelFacade _);
            bool isMine = entity.TryGetFacade(out IMiningFacilityFacade _);
            if (_local.IsLocal(entity.Owner) && (isStation || isMine)) WatchStructure(entity, isStation);
        }

        private void WatchStructure(IEntity entity, bool isStation)
        {
            IDamageObserverFacade damage = entity.GetFacade<IDamageObserverFacade>();
            // Held, not posted: the card stays while hits keep coming and leaves a lifetime after the last one.
            Action damaged = () =>
            {
                if (entity.Status.IsDestroyed) return;
                if (isStation) _notifications.Hold(BattleNotificationPriority.Urgent, "Station under attack", "attack.station");
                else _notifications.Hold(BattleNotificationPriority.Urgent, "Mining facility under attack", "attack.mine");
            };
            damage.Damaged += damaged;
            IHealthModelObserver health = null;
            Action healthChanged = null;
            if (isStation)
            {
                health = entity.Health();
                bool isCriticalArmed = entity.Health().HullPercentage > CRITICAL_HULL;
                healthChanged = () => isCriticalArmed = HandleStationHealthChanged(entity.Health(), isCriticalArmed);
                health.OnValueChanged += healthChanged;
            }
            _watched.Add(entity, (damage, damaged, health, healthChanged));
        }

        /// <returns>The new critical-armed flag.</returns>
        private bool HandleStationHealthChanged(IHealthModelObserver health, bool isCriticalArmed)
        {
            if (health.IsDestroyed) return isCriticalArmed;
            float hull = health.HullPercentage;
            if (hull > CRITICAL_REARM_HULL) return true;
            if (hull <= CRITICAL_HULL && isCriticalArmed)
            {
                _notifications.Post(BattleNotificationPriority.Urgent,
                    $"Station hull critical — {Mathf.CeilToInt(CRITICAL_HULL * 100f)}%");
                return false;
            }
            return isCriticalArmed;
        }

        private void HandleEntityRemoved(IEntity entity)
        {
            if (_watched.Remove(entity, out var watch)) Unwatch(watch);
        }

        private static void Unwatch((IDamageObserverFacade Damage, Action Damaged, IHealthModelObserver Health,
            Action HealthChanged) watch)
        {
            watch.Damage.Damaged -= watch.Damaged;
            if (watch.HealthChanged != null) watch.Health.OnValueChanged -= watch.HealthChanged;
        }
    }
}
