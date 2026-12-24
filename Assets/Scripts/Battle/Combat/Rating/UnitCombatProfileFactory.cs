using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>Turns a unit's stats and baked weapon loadout into per-class damage rates through the damage matrix.</summary>
    public static class UnitCombatProfileFactory
    {
        public static UnitCombatProfile Create(
            ShipClass shipClass,
            float hull,
            float shields,
            IReadOnlyList<WeaponLoadoutEntry> loadout,
            WeaponsData weaponsData,
            DamageMatrixData damageMatrix,
            IReadOnlyList<UnitCombatProfile> hangar,
            float warheadDamageMultiplier = 1f,
            float warheadReloadMultiplier = 1f,
            float shieldRegen = 0f,
            float speed = 0f,
            float price = 0f,
            FactionType? faction = null,
            UnitRole roles = UnitRole.None,
            IReadOnlyList<AbilityDamageRate> abilities = null,
            float unitDamageMultiplier = 1f)
        {
            float[] hullDps = new float[ForceComposition.ClassSlots];
            float[] shieldDps = new float[ForceComposition.ClassSlots];
            float[] piercingDps = new float[ForceComposition.ClassSlots];
            float[] fullHullDps = new float[ForceComposition.ClassSlots];
            float[] fullPiercingDps = new float[ForceComposition.ClassSlots];
            foreach (WeaponLoadoutEntry entry in loadout)
            {
                WeaponProfile weapon = weaponsData.GetProfile(entry.WeaponType)
                    .WithWarheadMultipliers(warheadDamageMultiplier, warheadReloadMultiplier)
                    .WithDamageMultiplier(unitDamageMultiplier);
                if (weapon.Reload <= 0f)
                    throw new InvalidOperationException($"{CombatLogKeys.Get(entry.WeaponType)} needs a positive reload to rate its damage.");

                // The unit's own faction scales its hits in combat (WeaponComponent.ApplyDamage), so the rating does too.
                float factionScale = faction.HasValue
                    ? damageMatrix.GetFactionDamageMultiplier(faction.Value, weapon.DamageType) : 1f;
                float dps = entry.Count * weapon.Damage * weapon.ShotsPerSalvo / weapon.Reload * factionScale;
                foreach (ShipClass target in ForceComposition.Classes)
                {
                    if (weapon.StrikecraftOnly && !target.IsStrikecraft() || weapon.ShipsOnly && target.IsStrikecraft())
                        continue;

                    float accuracy = Math.Min(1f, damageMatrix.GetAccuracy(weapon.DamageType, target) *
                        weapon.GetAccuracyBias(target));
                    AddHit(weapon.DamageType, target, dps * accuracy * weapon.GetDamageBias(target) *
                        BomberTorpedoDamage.GetMultiplier(shipClass, weapon.Traits, target));
                }
            }

            // G8.2: damage abilities (the Xyston superlaser) fight too; a beam always hits.
            if (abilities != null)
                foreach (AbilityDamageRate ability in abilities)
                    foreach (ShipClass target in ForceComposition.Classes)
                        AddHit(ability.DamageType, target, ability.DamagePerSecond * ability.ClassMultiplier(target));

            return new UnitCombatProfile(shipClass, hull, shields, hullDps, shieldDps, piercingDps, hangar, shieldRegen,
                speed, price, roles, fullHullDps, fullPiercingDps);

            void AddHit(DamageType damageType, ShipClass target, float hitDps)
            {
                int index = (int)target;
                float damageMultiplier = damageMatrix.GetDamageMultiplier(damageType, target);
                float fullDps = hitDps * damageMultiplier;
                // Like HealthModel.ApplyDamage: hull damage only. Squadrons take full damage (SquadronHealthModel).
                float scaledDps = target.IsStrikecraft() ? fullDps
                    : fullDps * damageMatrix.GetStructureDamageScale(damageType, target, shipClass.IsStrikecraft());
                if (damageMatrix.IsShieldPiercing(damageType))
                {
                    piercingDps[index] += scaledDps;
                    fullPiercingDps[index] += fullDps;
                    return;
                }

                hullDps[index] += scaledDps;
                fullHullDps[index] += fullDps;
                shieldDps[index] += hitDps * (target.IsStrikecraft()
                    ? damageMultiplier
                    : damageMatrix.GetShipShieldMultiplier(damageType));
            }
        }
    }
}
