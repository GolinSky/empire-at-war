using EmpireAtWar.Battle.Entities;
﻿using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using System;

namespace EmpireAtWar.Battle.Health
{
    public class HealthFacade: IDamageableFacade, IDamageObserverFacade
    {
        private readonly IHealthComponent _healthComponent;
        private readonly IMatchSession _session;

        public event Action Damaged;

        public HealthFacade(IHealthComponent healthComponent, IMatchSession session)
        {
            _healthComponent = healthComponent;
            _session = session;
        }

        // Online clients replay abilities and super weapons for their effects; only the host deals damage.
        public void ApplyDamage(float damage, DamageType damageType, int id) =>
            Apply(damage, damageType, id, fromStrikecraft: false);

        public void ApplyStrikecraftDamage(float damage, DamageType damageType, int id) =>
            Apply(damage, damageType, id, fromStrikecraft: true);

        private void Apply(float damage, DamageType damageType, int id, bool fromStrikecraft)
        {
            if (!_session.IsAuthority) return;
            float hull = _healthComponent.HealthModelObserver.Hull;
            float shields = _healthComponent.HealthModelObserver.Shields;
            if (fromStrikecraft) _healthComponent.ApplyStrikecraftDamage(damage, damageType, id);
            else _healthComponent.ApplyDamage(damage, damageType, id);
            if (_healthComponent.HealthModelObserver.Hull < hull ||
                _healthComponent.HealthModelObserver.Shields < shields)
                Damaged?.Invoke();
        }
    }
}
