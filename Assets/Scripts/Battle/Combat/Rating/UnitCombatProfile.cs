using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Full-health durability and damage output of one unit type, per target <see cref="ShipClass"/>.
    /// Damage rates already include the damage matrix multipliers, accuracy and structure damage scale.
    /// </summary>
    public sealed class UnitCombatProfile
    {
        private static readonly ShipClass[] _warshipClasses =
            { ShipClass.Corvette, ShipClass.Frigate, ShipClass.Cruiser, ShipClass.HeavyCruiser, ShipClass.Capital, ShipClass.BattleCruiser, ShipClass.Dreadnought };
        private static readonly ShipClass[] _strikecraftClasses =
            { ShipClass.Fighter, ShipClass.Bomber, ShipClass.Interceptor, ShipClass.HeroStrikecraft };

        private readonly float[] _hullDps;
        private readonly float[] _shieldDps;
        private readonly float[] _piercingDps;
        private readonly float[] _fullHullDps;
        private readonly float[] _fullPiercingDps;

        public ShipClass ShipClass { get; }
        public float Hull { get; }
        public float Shields { get; }

        /// <summary>Shield points restored per second at full strength (regeneration value / delay).</summary>
        public float ShieldRegen { get; }

        /// <summary>Squadrons the unit fields at the same time from its hangar.</summary>
        public IReadOnlyList<UnitCombatProfile> Hangar { get; }

        /// <summary>Cruise speed in units per second; 0 for a unit that cannot move (structures).</summary>
        public float Speed { get; }

        /// <summary>Purchase price in credits; 0 for a unit no faction sells (map heroes, hangar-only wings, structures).</summary>
        public float Price { get; }

        /// <summary>Designer roles from the ship's data asset; <see cref="UnitRole.None"/> for squadrons and structures.</summary>
        public UnitRole Roles { get; }

        /// <param name="hullDps">Hull damage per second of shield-blocked weapons, indexed by <see cref="ShipClass"/>.</param>
        /// <param name="shieldDps">Shield damage per second of the same weapons, indexed by <see cref="ShipClass"/>.</param>
        /// <param name="piercingDps">Hull damage per second of shield-piercing weapons, indexed by <see cref="ShipClass"/>.</param>
        /// <param name="shieldRegen">Shield points restored per second.</param>
        /// <param name="speed">Cruise speed in units per second.</param>
        /// <param name="price">Purchase price in credits.</param>
        /// <param name="fullHullDps"><paramref name="hullDps"/> before the structure damage scale; omitted when unscaled.</param>
        /// <param name="fullPiercingDps"><paramref name="piercingDps"/> before the structure damage scale; omitted when unscaled.</param>
        public UnitCombatProfile(
            ShipClass shipClass,
            float hull,
            float shields,
            float[] hullDps,
            float[] shieldDps,
            float[] piercingDps,
            IReadOnlyList<UnitCombatProfile> hangar,
            float shieldRegen = 0f,
            float speed = 0f,
            float price = 0f,
            UnitRole roles = UnitRole.None,
            float[] fullHullDps = null,
            float[] fullPiercingDps = null)
        {
            ShipClass = shipClass;
            Roles = roles;
            Speed = speed;
            Price = price;
            Hull = hull;
            Shields = shields;
            ShieldRegen = shieldRegen;
            _hullDps = hullDps;
            _shieldDps = shieldDps;
            _piercingDps = piercingDps;
            _fullHullDps = fullHullDps ?? hullDps;
            _fullPiercingDps = fullPiercingDps ?? piercingDps;
            Hangar = hangar;
        }

        /// <summary>
        /// Standalone fighting value against warships: the square root of durability times average hull damage
        /// (Lanchester), hangar squadrons included. Divided by price it ranks units by value per credit.
        /// </summary>
        public float GetCombatValue()
        {
            float durability = 0f;
            float dps = 0f;
            AddCombatValue(ref durability, ref dps);
            return (float)Math.Sqrt(durability * dps / _warshipClasses.Length);
        }

        /// <summary>
        /// Its own weapons deal more average hull damage to strikecraft than to warships (hangar excluded). Compares the
        /// weapons, so the structure damage scale, which slows hull damage to warships only, is left out.
        /// </summary>
        public bool IsStrikecraftSpecialist()
        {
            float strikecraftDps = 0f;
            float warshipDps = 0f;
            foreach (ShipClass target in _strikecraftClasses) strikecraftDps += FullHullDps(target) + FullPiercingDps(target);
            foreach (ShipClass target in _warshipClasses) warshipDps += FullHullDps(target) + FullPiercingDps(target);
            return strikecraftDps / _strikecraftClasses.Length > warshipDps / _warshipClasses.Length;
        }

        private void AddCombatValue(ref float durability, ref float dps)
        {
            durability += Hull + Shields;
            foreach (ShipClass target in _warshipClasses) dps += HullDps(target) + PiercingDps(target);
            foreach (UnitCombatProfile squadron in Hangar) squadron.AddCombatValue(ref durability, ref dps);
        }

        public float HullDps(ShipClass target) => _hullDps[(int)target];
        public float ShieldDps(ShipClass target) => _shieldDps[(int)target];
        public float PiercingDps(ShipClass target) => _piercingDps[(int)target];

        /// <summary><see cref="HullDps"/> without the structure damage scale: what a station's hull takes.</summary>
        public float FullHullDps(ShipClass target) => _fullHullDps[(int)target];

        /// <summary><see cref="PiercingDps"/> without the structure damage scale: what a station's hull takes.</summary>
        public float FullPiercingDps(ShipClass target) => _fullPiercingDps[(int)target];
    }
}
