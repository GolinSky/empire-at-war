using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Hud.Shared;

namespace EmpireAtWar.Ui.Hud.Notifications
{
    /// <summary>
    /// Own losses: heroes and capital ships named even off camera, other losses grouped.
    /// </summary>
    public sealed class UnitLossNotifier : IInitializable, ILateDisposable
    {
        private readonly IBattleNotifications _notifications;
        private readonly IEntityLocator _entities;
        private readonly ILocalPlayer _local;
        private readonly FactionCatalog _factions;
        private readonly Dictionary<IEntity, (IHealthModelObserver Health, Action Destroyed)> _watched =
            new Dictionary<IEntity, (IHealthModelObserver, Action)>();

        public UnitLossNotifier(IBattleNotifications notifications, IEntityLocator entities, ILocalPlayer local,
            FactionCatalog factions)
        {
            _notifications = notifications;
            _entities = entities;
            _local = local;
            _factions = factions;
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
            foreach (var watch in _watched.Values) watch.Health.OnDestroy -= watch.Destroyed;
            _watched.Clear();
        }

        private void HandleEntityAdded(IEntity entity)
        {
            if (_local.IsLocal(entity.Owner) && entity.TryGetFacade(out IUnitTypeFacade unit))
            {
                WatchLoss(entity, unit.UnitTypeId);
            }
        }

        private void WatchLoss(IEntity entity, UnitTypeId unitType)
        {
            IHealthModelObserver health = entity.Health();
            Action destroyed = () => PostLoss(entity.Status.ShipClass, unitType);
            health.OnDestroy += destroyed;
            _watched.Add(entity, (health, destroyed));
        }

        private void PostLoss(ShipClass shipClass, UnitTypeId unitType)
        {
            FactionData data = unitType.IsShip
                ? _factions.GetShipFactionData(unitType.ShipType)
                : _factions.GetSquadronFactionData(unitType.SquadronType);
            if (data.IsHero || shipClass is ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought)
            {
                _notifications.Post(BattleNotificationPriority.Urgent, $"{data.Name} destroyed", iconKey: data.IconKey);
            }
            else if (unitType.IsShip)
            {
                _notifications.Post(BattleNotificationPriority.Tactical, $"{data.Name} lost", "loss.ship", "{0} ships lost",
                    iconKey: data.IconKey);
            }
            else
            {
                _notifications.Post(BattleNotificationPriority.Tactical, $"{data.Name} squadron lost", "loss.squadron",
                    "{0} squadrons lost", iconKey: data.IconKey);
            }
        }

        private void HandleEntityRemoved(IEntity entity)
        {
            if (_watched.Remove(entity, out var watch)) watch.Health.OnDestroy -= watch.Destroyed;
        }
    }
}
