using System.Linq;
using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>Weapon types, weapons and damage types: rows with an id and a key, no assets of their own.</summary>
    public static class WeaponCreation
    {
        private const float NEUTRAL = 1f;

        /// <summary>A family without traits that deals the first damage type of the matrix.</summary>
        public static CreatedContent CreateFamily(WeaponsData weapons, DamageMatrixData damageMatrix, string name)
        {
            ContentIdentity identity = ContentIdentity.Create("weapon type", name,
                weapons.Families.Select(family => (int)family.Family), weapons.Families.Select(family => family.Key));
            ContentAssetWriter.AppendRow(weapons, "families", row =>
            {
                row.boxedValue = new WeaponFamilyRule();
                row.FindPropertyRelative("family").intValue = identity.Id;
                row.FindPropertyRelative("key").stringValue = identity.Key;
                row.FindPropertyRelative("damageType").intValue =
                    damageMatrix.DamageTypes.Select(profile => (int)profile.DamageType).FirstOrDefault();
            });
            return new CreatedContent(identity, weapons);
        }

        /// <summary>A light single weapon every unit may mount; its stats come from the family.</summary>
        public static CreatedContent CreateWeapon(WeaponsData weapons, string name, WeaponFamily family)
        {
            if (weapons.Families.All(rule => rule.Family != family))
            {
                throw new ContentCreationException($"There is no weapon type with id {(int)family}.");
            }

            ContentIdentity identity = ContentIdentity.Create("weapon", name,
                weapons.Weapons.Select(weapon => (int)weapon.WeaponType), weapons.Weapons.Select(weapon => weapon.Key));
            ContentAssetWriter.AppendRow(weapons, "weapons", row =>
            {
                row.boxedValue = new WeaponDefinition();
                row.FindPropertyRelative("weaponType").intValue = identity.Id;
                row.FindPropertyRelative("key").stringValue = identity.Key;
                row.FindPropertyRelative("displayName").stringValue = identity.DisplayName;
                row.FindPropertyRelative("family").intValue = (int)family;
            });
            return new CreatedContent(identity, weapons);
        }

        /// <summary>Full damage and certain hits against every ship class.</summary>
        public static CreatedContent CreateDamageType(DamageMatrixData damageMatrix, string name)
        {
            ContentIdentity identity = ContentIdentity.Create("damage type", name,
                damageMatrix.DamageTypes.Select(profile => (int)profile.DamageType),
                damageMatrix.DamageTypes.Select(profile => profile.Key));
            ShipClassValues neutral = new ShipClassValues(NEUTRAL, NEUTRAL, NEUTRAL, NEUTRAL, NEUTRAL, NEUTRAL,
                NEUTRAL, NEUTRAL, NEUTRAL, NEUTRAL, NEUTRAL, NEUTRAL);
            ContentAssetWriter.AppendRow(damageMatrix, "damageTypes", row =>
            {
                row.boxedValue = new DamageTypeProfile();
                row.FindPropertyRelative("damageType").intValue = identity.Id;
                row.FindPropertyRelative("key").stringValue = identity.Key;
                row.FindPropertyRelative("damage").boxedValue = neutral;
                row.FindPropertyRelative("accuracy").boxedValue = neutral;
            });
            return new CreatedContent(identity, damageMatrix);
        }
    }
}
