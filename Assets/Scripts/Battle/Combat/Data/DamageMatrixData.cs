using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    [CreateAssetMenu(fileName = nameof(DamageMatrixData), menuName = "Data/Weapon/DamageMatrixData")]
    public class DamageMatrixData : Data
    {
        [SerializeField] private List<DamageTypeProfile> damageTypes = new List<DamageTypeProfile>();
        private Dictionary<DamageType, DamageTypeProfile> _profiles;

        [Tooltip("Radius around the target that missed shots fly to.")]
        [SerializeField] private float missSpread = 6f;

        [Tooltip("Scale on hull and hardpoint damage ships take from ships; shields, squadrons and damage types that ignore it are unaffected.")]
        [SerializeField, Min(0f)] private float structureDamageScale = 1f;

        [Tooltip("Scale on hull and hardpoint damage ships take from squadrons (fighters, bombers, interceptors, heroes).")]
        [SerializeField, Min(0f)] private float strikecraftStructureDamageScale = 1f;

        [Tooltip("Scale on hull and hardpoint damage platforms, satellites and mining facilities take from ships; stations take full damage.")]
        [SerializeField, Min(0f)] private float buildingDamageScale = 1f;

        [Tooltip("Scale on hull and hardpoint damage platforms, satellites and mining facilities take from squadrons.")]
        [SerializeField, Min(0f)] private float strikecraftBuildingDamageScale = 1f;

        [Tooltip("Per-faction scale on one damage type, applied to every hit that faction's units fire.")]
        [SerializeField] private List<FactionDamageScale> factionDamageScales = new List<FactionDamageScale>();

        /// <summary>All damage types. A new damage type is one row added here.</summary>
        public IReadOnlyList<DamageTypeProfile> DamageTypes => damageTypes;
        public float MissSpread => missSpread;
        /// <summary>
        /// Scale on hull and hardpoint damage: 1 for damage types that ignore it (superweapons, abilities); the building
        /// scales for structures (stations opt out in their data); the ship scales otherwise. Squadron hits use their own.
        /// </summary>
        public float GetStructureDamageScale(DamageType damageType, ShipClass shipClass, bool fromStrikecraft)
        {
            if (GetProfile(damageType).IgnoresStructureScale) return 1f;
            if (shipClass == ShipClass.Structure)
                return fromStrikecraft ? strikecraftBuildingDamageScale : buildingDamageScale;
            return fromStrikecraft ? strikecraftStructureDamageScale : structureDamageScale;
        }

        public IReadOnlyDictionary<(DamageType, ShipClass), float> CopyAccuracy()
        {
            var accuracy = new Dictionary<(DamageType, ShipClass), float>();
            foreach (DamageTypeProfile profile in damageTypes)
                foreach (ShipClass shipClass in Enum.GetValues(typeof(ShipClass)))
                    accuracy.Add((profile.DamageType, shipClass), profile.Accuracy[shipClass]);
            return accuracy;
        }

        public float GetDamageMultiplier(DamageType damageType, ShipClass shipClass) =>
            GetProfile(damageType).Damage[shipClass];

        public float GetAccuracy(DamageType damageType, ShipClass shipClass) =>
            GetProfile(damageType).Accuracy[shipClass];

        public float GetShieldMultiplier(DamageType damageType) => GetProfile(damageType).VsShield;

        public float GetShipShieldMultiplier(DamageType damageType)
        {
            DamageTypeProfile profile = GetProfile(damageType);
            return profile.VsShield * profile.ShipShieldMultiplier;
        }

        public bool IsShieldPiercing(DamageType damageType) => GetProfile(damageType).ShieldPiercing;

        public bool StrikesHullDirectly(DamageType damageType) => GetProfile(damageType).StrikesHullDirectly;

        public bool IsLaser(DamageType damageType) => GetProfile(damageType).Laser;

        /// <summary>Scale on hits of this damage type fired by this faction's units; 1 when the faction has none.</summary>
        public float GetFactionDamageMultiplier(FactionType faction, DamageType damageType)
        {
            foreach (FactionDamageScale scale in factionDamageScales)
                if (scale.Faction == faction && scale.DamageType == damageType) return scale.Multiplier;
            return 1f;
        }

        private DamageTypeProfile GetProfile(DamageType damageType)
        {
            if (_profiles == null)
            {
                _profiles = new Dictionary<DamageType, DamageTypeProfile>();
                foreach (DamageTypeProfile profile in damageTypes)
                    _profiles.Add(profile.DamageType, profile);
            }

            return _profiles[damageType];
        }
    }
}
