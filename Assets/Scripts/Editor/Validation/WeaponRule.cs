using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Every mounted weapon has a row, and every row finds the rules its stats come from.</summary>
    public sealed class WeaponRule : IContentRule
    {
        public const string ROW = "weapon.row";
        public const string FAMILY = "weapon.family";
        public const string CALIBER = "weapon.caliber";
        public const string MOUNT = "weapon.mount";
        public const string DAMAGE_TYPE = "weapon.damage-type";
        public const string FACTION_COLOR = "weapon.faction-color";

        public IEnumerable<ContentFinding> Check(ContentAssets content) =>
            CheckMounted(content).Concat(CheckRows(content)).Concat(CheckFactionColors(content));

        private static IEnumerable<ContentFinding> CheckMounted(ContentAssets content)
        {
            HashSet<WeaponType> rows = new HashSet<WeaponType>(content.Weapons.Weapons.Select(weapon => weapon.WeaponType));
            IEnumerable<EntityView> views = content.GetShips()
                .Select(ship => (EntityView)ContentAssets.LoadComponent<ShipEntity>(ship.View))
                .Concat(content.GetSquadrons().Select(squadron => ContentAssets.LoadComponent<Squadron>(squadron.View)))
                .Concat(content.GetStructures().Select(structure => structure.View))
                .Where(view => view != null);
            foreach (EntityView view in views)
            {
                // Editor-only inspection of a prefab asset, so the lookup is required.
                foreach (WeaponHardPoint mount in view.GetComponentsInChildren<WeaponHardPoint>(true)
                             .Where(mount => !rows.Contains(mount.WeaponType)))
                {
                    yield return ContentFinding.Error(ROW, view,
                        $"{view.name}: {mount.name} mounts weapon id {(int)mount.WeaponType}, which has no weapon row");
                }
            }
        }

        private static IEnumerable<ContentFinding> CheckRows(ContentAssets content)
        {
            WeaponsData weapons = content.Weapons;
            HashSet<DamageType> damageTypes = new HashSet<DamageType>(content.DamageMatrix.DamageTypes.Select(row => row.DamageType));
            HashSet<WeaponFamily> families = new HashSet<WeaponFamily>(weapons.Families.Select(rule => rule.Family));
            HashSet<WeaponCaliber> calibers = new HashSet<WeaponCaliber>(weapons.Calibers.Select(rule => rule.Caliber));
            HashSet<WeaponMount> mounts = new HashSet<WeaponMount>(weapons.Mounts.Select(rule => rule.Mount));

            foreach (WeaponFamilyRule family in weapons.Families.Where(family => !damageTypes.Contains(family.DamageType)))
            {
                yield return ContentFinding.Error(DAMAGE_TYPE, weapons,
                    $"Family {family.Key}: damage type id {(int)family.DamageType} has no damage matrix row");
            }

            foreach (WeaponDefinition weapon in weapons.Weapons)
            {
                if (!families.Contains(weapon.Family))
                {
                    yield return ContentFinding.Error(FAMILY, weapons,
                        $"{weapon.Key}: family id {(int)weapon.Family} has no rule row");
                }

                if (!calibers.Contains(weapon.Caliber))
                {
                    yield return ContentFinding.Error(CALIBER, weapons, $"{weapon.Key}: caliber {weapon.Caliber} has no rule row");
                }

                if (!mounts.Contains(weapon.Mount))
                {
                    yield return ContentFinding.Error(MOUNT, weapons, $"{weapon.Key}: mount {weapon.Mount} has no rule row");
                }

                if (weapon.OverrideDamageType && !damageTypes.Contains(weapon.DamageType))
                {
                    yield return ContentFinding.Error(DAMAGE_TYPE, weapons,
                        $"{weapon.Key}: damage type id {(int)weapon.DamageType} has no damage matrix row");
                }
            }
        }

        private static IEnumerable<ContentFinding> CheckFactionColors(ContentAssets content)
        {
            HashSet<FactionType> colored = new HashSet<FactionType>(content.Weapons.FactionColors.Select(row => row.Faction));
            return content.GetFactions().Where(faction => !colored.Contains(faction.FactionType))
                .Select(faction => ContentFinding.Error(FACTION_COLOR, content.Weapons, $"{faction.Key}: no bolt color row"));
        }
    }
}
