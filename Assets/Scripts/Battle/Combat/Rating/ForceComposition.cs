using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// A group of units reduced to what decides a fight: how much hull and shield sits in each
    /// <see cref="ShipClass"/>, and how fast the group damages each class.
    /// </summary>
    public sealed class ForceComposition
    {
        public static readonly IReadOnlyList<ShipClass> Classes =
            Enum.GetValues(typeof(ShipClass)).Cast<ShipClass>().ToArray();

        /// <summary>Array length that fits every <see cref="ShipClass"/> value as an index.</summary>
        public static readonly int ClassSlots = Classes.Max(shipClass => (int)shipClass) + 1;

        private readonly float[] _hull = new float[ClassSlots];
        private readonly float[] _shields = new float[ClassSlots];
        private readonly float[] _hullDps = new float[ClassSlots];
        private readonly float[] _shieldDps = new float[ClassSlots];
        private readonly float[] _piercingDps = new float[ClassSlots];
        private readonly float[] _units = new float[ClassSlots];
        private readonly float[] _maxHull = new float[ClassSlots];
        private readonly float[] _shieldRegen = new float[ClassSlots];
        // Extra damage siege attackers deal per structure kind, indexed like SIEGE_KINDS.
        private static readonly StructureKind[] SIEGE_KINDS = { StructureKind.SpaceStation, StructureKind.DefendPlatform };
        private readonly float[] _siegeBonusHullDps = new float[SIEGE_KINDS.Length];
        private readonly float[] _siegeBonusShieldDps = new float[SIEGE_KINDS.Length];
        private readonly float[] _siegeBonusPiercingDps = new float[SIEGE_KINDS.Length];
        // A station's hull takes full damage, other structures the building damage scale.
        private float _stationHull;
        private float _stationShields;
        private float _stationHullDps;
        private float _stationPiercingDps;
        private int _repairSources;
        private float _repairFractionPerSource;
        private int _repairHealersPerTarget;

        public int UnitCount { get; private set; }
        public bool IsEmpty => UnitCount == 0;
        /// <summary>
        /// Summed purchase price of the units in credits (<see cref="UnitCombatProfile.Price"/>); 0 for units no faction
        /// sells (structures, heroes). What losing the force costs, for <see cref="CombatMatchup.ExpectedGain"/>.
        /// </summary>
        public float Value { get; private set; }

        /// <summary>Current hull plus shields of every unit in the force.</summary>
        public float Durability
        {
            get
            {
                float durability = 0f;
                for (int i = 0; i < ClassSlots; i++) durability += _hull[i] + _shields[i];
                return durability;
            }
        }

        /// <summary>Adds one unit at its current health.</summary>
        /// <param name="offenseScale">Share of the unit's weapons still firing (0..1).</param>
        public void Add(UnitCombatProfile profile, float hull, float shields, float offenseScale) =>
            Add(profile, hull, shields, offenseScale, profile.ShieldRegen);

        /// <summary>Adds one unit at its current health with its live shield regeneration (0 without a shield generator).</summary>
        public void Add(UnitCombatProfile profile, float hull, float shields, float offenseScale, float shieldRegen)
        {
            int unitClass = (int)profile.ShipClass;
            _hull[unitClass] += hull;
            _shields[unitClass] += shields;
            _units[unitClass] += 1f;
            _maxHull[unitClass] += profile.Hull;
            _shieldRegen[unitClass] += shieldRegen;
            Value += profile.Price;
            // Indexed: foreach over the IReadOnlyList boxes an enumerator, and the AI adds hundreds of units per frame.
            for (int i = 0; i < Classes.Count; i++)
            {
                ShipClass target = Classes[i];
                int index = (int)target;
                _hullDps[index] += profile.HullDps(target) * offenseScale;
                _shieldDps[index] += profile.ShieldDps(target) * offenseScale;
                _piercingDps[index] += profile.PiercingDps(target) * offenseScale;
            }

            float stationHullDps = profile.FullHullDps(ShipClass.Structure) * offenseScale;
            float stationPiercingDps = profile.FullPiercingDps(ShipClass.Structure) * offenseScale;
            _stationHullDps += stationHullDps;
            _stationPiercingDps += stationPiercingDps;
            for (int i = 0; i < SIEGE_KINDS.Length; i++)
            {
                float siegeBonus = SiegeDamage.GetMultiplier(profile.ShipClass, SIEGE_KINDS[i]) - 1f;
                if (siegeBonus <= 0f) continue;
                bool isStation = SIEGE_KINDS[i] == StructureKind.SpaceStation;
                _siegeBonusHullDps[i] += siegeBonus *
                    (isStation ? stationHullDps : profile.HullDps(ShipClass.Structure) * offenseScale);
                _siegeBonusShieldDps[i] += siegeBonus * profile.ShieldDps(ShipClass.Structure) * offenseScale;
                _siegeBonusPiercingDps[i] += siegeBonus *
                    (isStation ? stationPiercingDps : profile.PiercingDps(ShipClass.Structure) * offenseScale);
            }

            UnitCount++;
        }

        /// <summary>
        /// Adds a station with its weapons at the given hull and shields, without shield regeneration. Its hull takes full
        /// damage (<c>IHealthData.TakesFullStructureDamage</c>), unlike the other structures.
        /// </summary>
        public void AddStation(UnitCombatProfile profile, float hull, float shields)
        {
            Add(profile, hull, shields, 1f, 0f);
            _stationHull += hull;
            _stationShields += shields;
        }

        /// <summary>Adds one unit at full health, optionally with the squadrons its hangar fields.</summary>
        public void AddNew(UnitCombatProfile profile, bool includeHangar)
        {
            Add(profile, profile.Hull, profile.Shields, 1f);
            if (!includeHangar)
            {
                return;
            }

            foreach (UnitCombatProfile squadron in profile.Hangar)
            {
                AddNew(squadron, false);
            }
        }

        /// <summary>
        /// Adds a repairer that stands within its radius of this force: it restores
        /// <paramref name="fractionPerSecond"/> of a unit's maximum hull per second, and at most
        /// <paramref name="healersPerTarget"/> repairers work on one unit.
        /// </summary>
        public void AddRepairSource(float fractionPerSecond, int healersPerTarget)
        {
            _repairSources++;
            _repairFractionPerSource = Math.Max(_repairFractionPerSource, fractionPerSecond);
            _repairHealersPerTarget = Math.Max(_repairHealersPerTarget, healersPerTarget);
        }

        public int RepairSources => _repairSources;

        /// <summary>Share of one focused unit's maximum hull restored per second by the repairers in range.</summary>
        public float RepairFractionPerSecond => _repairFractionPerSource * Math.Min(_repairSources, _repairHealersPerTarget);

        public void Add(ForceComposition other)
        {
            for (int i = 0; i < ClassSlots; i++)
            {
                _hull[i] += other._hull[i];
                _shields[i] += other._shields[i];
                _units[i] += other._units[i];
                _maxHull[i] += other._maxHull[i];
                _shieldRegen[i] += other._shieldRegen[i];
                _hullDps[i] += other._hullDps[i];
                _shieldDps[i] += other._shieldDps[i];
                _piercingDps[i] += other._piercingDps[i];
            }
            for (int i = 0; i < SIEGE_KINDS.Length; i++)
            {
                _siegeBonusHullDps[i] += other._siegeBonusHullDps[i];
                _siegeBonusShieldDps[i] += other._siegeBonusShieldDps[i];
                _siegeBonusPiercingDps[i] += other._siegeBonusPiercingDps[i];
            }
            AddStations(other, 1f);
            AddRepair(other);
            UnitCount += other.UnitCount;
            Value += other.Value;
        }

        private void AddStations(ForceComposition other, float share)
        {
            _stationHull += other._stationHull * share;
            _stationShields += other._stationShields * share;
            _stationHullDps += other._stationHullDps * share;
            _stationPiercingDps += other._stationPiercingDps * share;
        }

        private void AddRepair(ForceComposition other)
        {
            _repairSources += other._repairSources;
            _repairFractionPerSource = Math.Max(_repairFractionPerSource, other._repairFractionPerSource);
            _repairHealersPerTarget = Math.Max(_repairHealersPerTarget, other._repairHealersPerTarget);
        }

        /// <summary>
        /// Adds <paramref name="share"/> (≥ 0) of <paramref name="other"/>: an estimate of a part of a force, or of
        /// several such forces when the share exceeds 1.
        /// </summary>
        public void AddShare(ForceComposition other, float share)
        {
            for (int i = 0; i < ClassSlots; i++)
            {
                _hull[i] += other._hull[i] * share;
                _shields[i] += other._shields[i] * share;
                _units[i] += other._units[i] * share;
                _maxHull[i] += other._maxHull[i] * share;
                _shieldRegen[i] += other._shieldRegen[i] * share;
                _hullDps[i] += other._hullDps[i] * share;
                _shieldDps[i] += other._shieldDps[i] * share;
                _piercingDps[i] += other._piercingDps[i] * share;
            }
            for (int i = 0; i < SIEGE_KINDS.Length; i++)
            {
                _siegeBonusHullDps[i] += other._siegeBonusHullDps[i] * share;
                _siegeBonusShieldDps[i] += other._siegeBonusShieldDps[i] * share;
                _siegeBonusPiercingDps[i] += other._siegeBonusPiercingDps[i] * share;
            }
            AddStations(other, share);
            AddRepair(other);
            UnitCount += other.UnitCount;
            Value += other.Value * share;
        }

        public void CopyFrom(ForceComposition other)
        {
            Array.Copy(other._hull, _hull, ClassSlots);
            Array.Copy(other._shields, _shields, ClassSlots);
            Array.Copy(other._hullDps, _hullDps, ClassSlots);
            Array.Copy(other._shieldDps, _shieldDps, ClassSlots);
            Array.Copy(other._piercingDps, _piercingDps, ClassSlots);
            Array.Copy(other._units, _units, ClassSlots);
            Array.Copy(other._maxHull, _maxHull, ClassSlots);
            Array.Copy(other._shieldRegen, _shieldRegen, ClassSlots);
            Array.Copy(other._siegeBonusHullDps, _siegeBonusHullDps, SIEGE_KINDS.Length);
            Array.Copy(other._siegeBonusShieldDps, _siegeBonusShieldDps, SIEGE_KINDS.Length);
            Array.Copy(other._siegeBonusPiercingDps, _siegeBonusPiercingDps, SIEGE_KINDS.Length);
            _stationHull = other._stationHull;
            _stationShields = other._stationShields;
            _stationHullDps = other._stationHullDps;
            _stationPiercingDps = other._stationPiercingDps;
            _repairSources = other._repairSources;
            _repairFractionPerSource = other._repairFractionPerSource;
            _repairHealersPerTarget = other._repairHealersPerTarget;
            UnitCount = other.UnitCount;
            Value = other.Value;
        }

        /// <summary>Drops every unit's shields and shield regeneration: the force as it fights in an ion storm.</summary>
        public void RemoveShields()
        {
            Array.Clear(_shields, 0, ClassSlots);
            Array.Clear(_shieldRegen, 0, ClassSlots);
            _stationShields = 0f;
        }

        public void Clear()
        {
            Array.Clear(_hull, 0, ClassSlots);
            Array.Clear(_shields, 0, ClassSlots);
            Array.Clear(_hullDps, 0, ClassSlots);
            Array.Clear(_shieldDps, 0, ClassSlots);
            Array.Clear(_piercingDps, 0, ClassSlots);
            Array.Clear(_units, 0, ClassSlots);
            Array.Clear(_maxHull, 0, ClassSlots);
            Array.Clear(_shieldRegen, 0, ClassSlots);
            Array.Clear(_siegeBonusHullDps, 0, SIEGE_KINDS.Length);
            Array.Clear(_siegeBonusShieldDps, 0, SIEGE_KINDS.Length);
            Array.Clear(_siegeBonusPiercingDps, 0, SIEGE_KINDS.Length);
            _stationHull = 0f;
            _stationShields = 0f;
            _stationHullDps = 0f;
            _stationPiercingDps = 0f;
            _repairSources = 0;
            _repairFractionPerSource = 0f;
            _repairHealersPerTarget = 0;
            UnitCount = 0;
            Value = 0f;
        }

        public float Units(ShipClass shipClass) => _units[(int)shipClass];
        public float Hull(ShipClass shipClass) => _hull[(int)shipClass];
        public float Shields(ShipClass shipClass) => _shields[(int)shipClass];
        public float HullDps(ShipClass target) => _hullDps[(int)target];
        public float ShieldDps(ShipClass target) => _shieldDps[(int)target];
        public float PiercingDps(ShipClass target) => _piercingDps[(int)target];

        /// <summary>The stations' part of the hull in <see cref="ShipClass.Structure"/>.</summary>
        internal float StationHull => _stationHull;
        internal float StationShields => _stationShields;
        /// <summary>Hull damage per second against a station, without the siege bonus.</summary>
        internal float StationHullDps => _stationHullDps;
        internal float StationPiercingDps => _stationPiercingDps;

        /// <summary>Average shield regeneration per second of one unit of the class.</summary>
        public float ShieldRegenPerUnit(ShipClass shipClass)
        {
            float units = _units[(int)shipClass];
            return units > 0f ? _shieldRegen[(int)shipClass] / units : 0f;
        }

        /// <summary>Hull per second the repairers in range restore on one focused unit of the class (never strikecraft).</summary>
        public float HullRepairPerUnit(ShipClass shipClass)
        {
            float units = _units[(int)shipClass];
            return units > 0f && !shipClass.IsStrikecraft()
                ? RepairFractionPerSecond * _maxHull[(int)shipClass] / units
                : 0f;
        }

        internal (float Hull, float Shields, float Piercing) DamageRates(ShipClass target, StructureKind? kind)
        {
            if (target != ShipClass.Structure || !SiegeDamage.IsEligibleTarget(kind))
                return (HullDps(target), ShieldDps(target), PiercingDps(target));
            // Second stations take the same siege damage and full hull damage as the main station.
            bool isPlatform = kind == StructureKind.DefendPlatform;
            int siege = isPlatform ? 1 : 0;
            return ((isPlatform ? HullDps(target) : _stationHullDps) + _siegeBonusHullDps[siege],
                ShieldDps(target) + _siegeBonusShieldDps[siege],
                (isPlatform ? PiercingDps(target) : _stationPiercingDps) + _siegeBonusPiercingDps[siege]);
        }
    }
}
