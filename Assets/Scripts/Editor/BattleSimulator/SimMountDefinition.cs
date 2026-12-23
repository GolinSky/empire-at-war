using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Editor.BattleSimulator
{
    public sealed class SimMountDefinition
    {
        public WeaponProfile Profile;
        public int HardPointId;
        public int UnlockLevel = 1;
        public float DamageDuration;
        // Beams and ion pulses reach the target after a fixed time; other shots fly distance / projectile speed.
        public bool HasFixedFlight;
        public float FixedFlightSeconds;
        // FighterTorpedoHardPoint: one salvo per attack run, and only at ships whatever the weapon.
        public bool OncePerAttackRun;
        // WeaponHardPoint.salvoFollower: the mount that fires at this mount's target right after it.
        public SimMountDefinition SalvoFollower;

        /// <summary>WeaponHardPoint.CanEngage without a spawned mount.</summary>
        public bool CanEngage(ShipClass targetClass) => targetClass.IsStrikecraft()
            ? !OncePerAttackRun && !Profile.ShipsOnly
            : !Profile.StrikecraftOnly;
    }
}
