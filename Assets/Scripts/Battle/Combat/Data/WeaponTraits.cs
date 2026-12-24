using System;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Rules a weapon family switches on in its data row. A new family picks from these; a new trait needs the code
    /// that reads it.
    /// </summary>
    [Flags]
    public enum WeaponTraits
    {
        None = 0,
        /// <summary>Never fires at fighters, bombers and interceptors.</summary>
        ShipsOnly = 1,
        /// <summary>Missiles and torpedoes: launcher fire-rate effects apply, weapon power does not.</summary>
        Launcher = 2,
        /// <summary>Guards its own hull: full circle, no caliber, and a longer reach of the unit never extends it.</summary>
        PointDefense = 4,
        /// <summary>Squadron missiles and torpedoes: the squadron's warhead multipliers apply.</summary>
        SquadronWarhead = 8,
        /// <summary>Hits capital-sized ships harder when a bomber squadron fires it.</summary>
        BomberTorpedo = 16,
        /// <summary>A heavier caliber draws a longer bolt.</summary>
        CaliberBoltLength = 32,
    }
}
