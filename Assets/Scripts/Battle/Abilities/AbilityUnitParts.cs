using System;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Parts of a ship or squadron that exist only for an ability. The unit's installer adds the parts its abilities ask
    /// for (<see cref="ShipAbilitySettings.UnitParts"/>).
    /// </summary>
    [Flags]
    public enum AbilityUnitParts
    {
        None = 0,
        /// <summary>The gravity well's emitter on the hull.</summary>
        GravityWellEmitter = 1,
        /// <summary>The hull's cloak visuals.</summary>
        Cloak = 2,
        /// <summary>Alert lamps, on views that bind them.</summary>
        WeaponPowerBeacons = 4,
        /// <summary>The muzzle a spinal beam starts from.</summary>
        SpinalBeamMuzzle = 8,
        /// <summary>Moving squadron wings.</summary>
        SFoils = 16
    }
}
