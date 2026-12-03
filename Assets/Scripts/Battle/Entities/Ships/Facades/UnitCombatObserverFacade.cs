using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Vision;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public sealed class UnitCombatObserverFacade : IUnitCombatObserverFacade
    {
        private readonly IWeaponComponent _weapon;
        private readonly IRadarModelObserver _radar;
        private readonly UnitOrderModel _orders;

        public float WeaponRange => _weapon.AttackDistance;
        public float RadarRange => _radar.Range;
        public IEntity Target
        {
            get
            {
                if (_orders.Target != null) return _orders.Target;
                for (int i = 0; i < _radar.Enemies.Count; i++)
                {
                    IEntity contact = _radar.Enemies[i];
                    if (!contact.HealthModel.IsDestroyed && contact.HealthModel.HasUnits && IsAttacking(contact))
                        return contact;
                }
                return null;
            }
        }

        public bool IsAttacking(IEntity target) =>
            ReferenceEquals(_orders.Target, target) || _weapon.HasTarget(target.GetFacade<IDamageableFacade>());

        public UnitCombatObserverFacade(IWeaponComponent weapon, IRadarModelObserver radar, UnitOrderModel orders)
        {
            _weapon = weapon;
            _radar = radar;
            _orders = orders;
        }
    }
}
