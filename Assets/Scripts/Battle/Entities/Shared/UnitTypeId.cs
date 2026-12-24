using System;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Identifies a selectable unit kind: one ship type or one squadron type.</summary>
    public readonly struct UnitTypeId : IEquatable<UnitTypeId>
    {
        private readonly Category _category;

        private readonly int _type;

        public bool IsShip => _category == Category.Ship;
        public bool IsSquadron => _category == Category.Squadron;

        /// <summary>Stable id inside its category; ship and squadron ids overlap, and 0 is a real unit.</summary>
        public int Id => _type;

        public ShipType ShipType => IsShip
            ? (ShipType)_type
            : throw new InvalidOperationException($"{this} is not a ship type.");

        public SquadronType SquadronType => IsSquadron
            ? (SquadronType)_type
            : throw new InvalidOperationException($"{this} is not a squadron type.");

        private UnitTypeId(Category category, int type)
        {
            _category = category;
            _type = type;
        }

        public static UnitTypeId Ship(ShipType shipType) => new UnitTypeId(Category.Ship, (int)shipType);

        public static UnitTypeId Squadron(SquadronType squadronType) => new UnitTypeId(Category.Squadron, (int)squadronType);

        public static UnitTypeId FromShipId(int id) => new UnitTypeId(Category.Ship, id);

        public static UnitTypeId FromSquadronId(int id) => new UnitTypeId(Category.Squadron, id);

        public bool Equals(UnitTypeId other) => _category == other._category && _type == other._type;

        public override bool Equals(object obj) => obj is UnitTypeId other && Equals(other);

        public override int GetHashCode() => ((int)_category * 397) ^ _type;

        /// <summary>The unit definition's key.</summary>
        public override string ToString() => UnitKeys.Get(this);

        public static bool operator ==(UnitTypeId left, UnitTypeId right) => left.Equals(right);

        public static bool operator !=(UnitTypeId left, UnitTypeId right) => !left.Equals(right);

        private enum Category
        {
            Ship,
            Squadron
        }
    }
}
