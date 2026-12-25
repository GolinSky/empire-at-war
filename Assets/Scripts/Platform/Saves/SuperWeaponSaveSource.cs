using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>Superweapon states and cooldowns; a charging weapon's build time is in its owner's production.</summary>
    public sealed class SuperWeaponSaveSource : PlayerSaveSource
    {
        private readonly SuperWeaponCatalog _catalog;
        private readonly SuperWeaponModel _superWeapons;

        public SuperWeaponSaveSource(PlayerSaveRegistry registry, PlayerSlot owner, SuperWeaponModel superWeapons, SuperWeaponCatalog catalog)
            : base(registry, owner)
        {
            _catalog = catalog;
            _superWeapons = superWeapons;
        }

        public override void Capture(PlayerSave save) => save.SuperWeapons = _catalog.Types
            .Select(type => SuperWeaponSave.Create(type, _superWeapons.GetState(type), _superWeapons.GetCooldownRemaining(type)))
            .ToArray();

        public override void RestoreBeforeUnits(PlayerSave save)
        {
            foreach (SuperWeaponSave weapon in save.SuperWeapons)
                _superWeapons.Restore(weapon.Type, weapon.State, weapon.Cooldown);
        }
    }
}
