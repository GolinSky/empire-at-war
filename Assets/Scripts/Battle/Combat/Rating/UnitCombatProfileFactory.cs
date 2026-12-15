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
            foreach (WeaponLoadoutEntry entry in loadout)
            {
                WeaponProfile weapon = weaponsData.GetProfile(entry.WeaponType)
                    .WithWarheadMultipliers(warheadDamageMultiplier, warheadReloadMultiplier)
                    .WithDamageMultiplier(unitDamageMultiplier);
                if (weapon.Reload <= 0f)
                    throw new InvalidOperationException($"{entry.WeaponType} needs a positive reload to rate its damage.");

                // The unit's own faction scales its hits in combat (WeaponComponent.ApplyDamage), so the rating does too.
                float factionScale = faction.HasValue
                    ? damageMatrix.GetFactionDamageMultiplier(faction.Value, weapon.DamageType) : 1f;
                float dps = entry.Count * weapon.Damage * weapon.ShotsPerSalvo / weapon.Reload * factionScale;
                bool piercing = damageMatrix.IsShieldPiercing(weapon.DamageType);
                foreach (ShipClass target in ForceComposition.Classes)
                {
                    if (weapon.StrikecraftOnly && !target.IsStrikecraft() || weapon.ShipsOnly && target.IsStrikecraft())
                        continue;

                    int index = (int)target;
                    float accuracy = Math.Min(1f, damageMatrix.GetAccuracy(weapon.DamageType, target) *
                        weapon.GetAccuracyBias(target));
                    float hitDps = dps * accuracy * weapon.GetDamageBias(target) *
                        BomberTorpedoDamage.GetMultiplier(shipClass, weapon.Family, target);
                    float hullHitDps = hitDps * damageMatrix.GetDamageMultiplier(weapon.DamageType, target);
                    if (piercing)
                    {
                        piercingDps[index] += hullHitDps;
                    }
                    else
                    {
                        float shieldMultiplier = target.IsStrikecraft()
                            ? damageMatrix.GetDamageMultiplier(weapon.DamageType, target)
                            : damageMatrix.GetShipShieldMultiplier(weapon.DamageType);
                        hullDps[index] += hullHitDps;
                        shieldDps[index] += hitDps * shieldMultiplier;
                    }
                }
            }

            // G8.2: damage abilities (the Xyston superlaser) fight too; a beam always hits.
            if (abilities != null)
                foreach (AbilityDamageRate ability in abilities)
                {
                    bool piercing = damageMatrix.IsShieldPiercing(ability.DamageType);
                    foreach (ShipClass target in ForceComposition.Classes)
                    {
                        int index = (int)target;
                        float hitDps = ability.DamagePerSecond * ability.ClassMultiplier(target);
                        float hullHitDps = hitDps * damageMatrix.GetDamageMultiplier(ability.DamageType, target);
                        if (piercing) piercingDps[index] += hullHitDps;
                        else
                        {
                            hullDps[index] += hullHitDps;
                            shieldDps[index] += hitDps * (target.IsStrikecraft()
                                ? damageMatrix.GetDamageMultiplier(ability.DamageType, target)
                                : damageMatrix.GetShipShieldMultiplier(ability.DamageType));
                        }
                    }
                }

            return new UnitCombatProfile(shipClass, hull, shields, hullDps, shieldDps, piercingDps, hangar, shieldRegen,
                speed, price, roles);
        }
    }
}
