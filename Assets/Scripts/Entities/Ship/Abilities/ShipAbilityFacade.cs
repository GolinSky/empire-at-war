using System.Collections.Generic;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Components.Radar;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.Ship.Data;
using EmpireAtWar.Entities.Ship.StateMachine;
using EmpireAtWar.Extensions;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Services.ShipAbilities;
using UnityEngine;
using VContainer;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Entities.Ship.Abilities
{
    public sealed class ShipAbilityFacade : IAbilityCasterFacade
    {
        private readonly IEntityLocator _entities;

        private readonly List<ShipAbilitySlot> _slots = new List<ShipAbilitySlot>();
        private readonly Transform _viewTransform;

        private readonly long _entityId;

        public IReadOnlyList<ShipAbilitySlot> Slots => _slots;
        public CombatModifiers Modifiers { get; }
        public Vector3 WorldPosition => _viewTransform.position;
        public IEntity Entity => _entities.GetEntity(_entityId);
        public long EntityId => _entityId;
        public IHealthModelObserver Health { get; }
        public float RadarRange { get; }
        public bool PicksStrikecraft { get; }

        public ShipAbilityFacade(IHealthModelObserver health, IEntityLocator entities,
            IRadarModelObserver radar, ShipData data,
            ShipAbilityCatalog catalog,
            CombatModifiers modifiers, [Key(EntityBindType.ViewTransform)] Transform viewTransform, long entityId)
        {
            Modifiers = modifiers;
            Health = health;
            RadarRange = radar.Range;
            PicksStrikecraft = ShipEngagement.PicksStrikecraft(data.Roles, data.ShipClass);
            _viewTransform = viewTransform;
            _entities = entities;
            _entityId = entityId;
            foreach (ShipAbilityId id in data.Abilities)
                _slots.Add(new ShipAbilitySlot(id: id, definition: catalog.Get(id), owner: this));
        }
    }
}
