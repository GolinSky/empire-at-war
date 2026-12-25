using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using System.Collections.Generic;
using System.Text;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>
    /// Host: counts moving ships and slow ones by cause (_net.csv columns) and lists each slow ship (_speed.csv).
    /// A slow ship can count under several causes.
    /// </summary>
    public sealed class HostShipSpeedStats
    {
        private readonly IEntityLocator _entities;
        private readonly StringBuilder _abilities = new StringBuilder();

        public HostShipSpeedStats(IEntityLocator entities) => _entities = entities;

        public void Collect(NetworkStatsRow row, List<SlowShipSample> slowShips)
        {
            int moving = 0;
            int slow = 0;
            int pace = 0, ability = 0, engine = 0, enemy = 0, turn = 0, other = 0;
            foreach (IEntity entity in _entities.Entities)
            {
                if (entity.Status.IsDestroyed || !entity.TryGetFacade(out IShipSpeedFacade speed)) continue;
                ShipSpeedSample sample = speed.SpeedSample;
                if (!sample.IsMoving) continue;
                moving++;
                if (!SlowShipClassifier.IsSlow(sample)) continue;
                slow++;
                string activeAbilities = ActiveAbilities(entity);
                SlowShipCause causes = SlowShipClassifier.Classify(sample, activeAbilities.Length > 0);
                if ((causes & SlowShipCause.Pace) != 0) pace++;
                if ((causes & SlowShipCause.Ability) != 0) ability++;
                if ((causes & SlowShipCause.Engine) != 0) engine++;
                if ((causes & SlowShipCause.EnemyEffect) != 0) enemy++;
                if ((causes & SlowShipCause.Turn) != 0) turn++;
                if ((causes & SlowShipCause.Other) != 0) other++;
                string order = entity.TryGetFacade(out IUnitOrderObserverFacade orders) ? orders.CurrentOrder.ToString() : "";
                slowShips.Add(new SlowShipSample(entity.Id, entity.Owner.ToString(),
                    entity.Status.ShipClass.ToString(), sample, order, activeAbilities, causes));
            }
            row.Set("ships_moving", moving);
            row.Set("ships_slow", slow);
            row.Set("slow_by_pace", pace);
            row.Set("slow_by_ability", ability);
            row.Set("slow_by_engine", engine);
            row.Set("slow_by_enemy_effect", enemy);
            row.Set("slow_by_turn", turn);
            row.Set("slow_other", other);
        }

        private string ActiveAbilities(IEntity entity)
        {
            if (!entity.TryGetFacade(out IAbilitySlotsFacade caster)) return "";
            _abilities.Clear();
            foreach (ShipAbilitySlot slot in caster.Slots)
            {
                if (slot.State != ShipAbilityState.Active) continue;
                if (_abilities.Length > 0) _abilities.Append(';');
                _abilities.Append(ShipAbilityKeys.Get(slot.Id));
            }
            return _abilities.ToString();
        }
    }
}
