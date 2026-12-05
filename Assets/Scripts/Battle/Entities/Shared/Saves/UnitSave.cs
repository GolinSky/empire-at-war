using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Health;
using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>One living ship or squadron: identity, pose, health and order. Abilities and hangar are filled in by the save service.</summary>
    [Serializable]
    public sealed class UnitSave
    {
        [SerializeField] private long id;
        [SerializeField] private int owner;
        [SerializeField] private bool isShip;
        [SerializeField] private ShipType shipType;
        [SerializeField] private SquadronType squadronType;
        [SerializeField] private Vector3 position;
        [SerializeField] private Quaternion rotation;
        [SerializeField] private UnitHealthSave health;
        [SerializeField] private UnitOrderSave order;
        [SerializeField] private AbilitySlotSave[] abilities = Array.Empty<AbilitySlotSave>();
        [SerializeField] private bool hasHangar;
        [SerializeField] private bool autoPowerDisabled;
        [SerializeField] private HangarSave hangar;

        public long Id => id;
        public PlayerId Owner => new PlayerId(owner);
        public UnitTypeId UnitType => isShip ? UnitTypeId.Ship(shipType) : UnitTypeId.Squadron(squadronType);
        public Vector3 Position => position;
        public Quaternion Rotation => rotation;
        public UnitHealthSave Health => health;
        public UnitOrderSave Order => order;
        public AbilitySlotSave[] Abilities => abilities;
        public bool AutoPowerEnabled => !autoPowerDisabled;

        public UnitSave WithAutoPower(bool enabled)
        {
            autoPowerDisabled = !enabled;
            return this;
        }
        /// <summary>Null when the unit has no hangar.</summary>
        public HangarSave Hangar => hasHangar ? hangar : null;

        public static UnitSave Create(long id, PlayerId owner, UnitTypeId unitType, Vector3 position, Quaternion rotation,
            UnitHealthSave health, UnitOrderSave order) => new UnitSave
        {
            id = id,
            owner = owner.Index,
            isShip = unitType.IsShip,
            shipType = unitType.IsShip ? unitType.ShipType : default,
            squadronType = unitType.IsSquadron ? unitType.SquadronType : default,
            position = position,
            rotation = rotation,
            health = health,
            order = order
        };

        public UnitSave WithAbilities(AbilitySlotSave[] slots)
        {
            abilities = slots;
            return this;
        }

        internal void SetMigratedHealth(UnitHealthSave save) => health = save;

        /// <param name="save">Null removes the hangar, for a unit whose current data has no bays.</param>
        public UnitSave WithHangar(HangarSave save)
        {
            hasHangar = save != null;
            hangar = save;
            return this;
        }
    }
}
