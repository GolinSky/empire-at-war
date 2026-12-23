using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Editor.BattleSimulator
{
    public sealed class SimMount
    {
        private const double TIME_EPSILON = 0.000001;

        public SimMountDefinition Definition;
        public HitAccumulator Hits;
        public HardPointModel HardPoint;
        public double SalvoStart;
        // End of the reload of the last salvo that really fired; a mount that has not fired is not reloading.
        public double ReloadEnd = double.NegativeInfinity;
        public int Shot;
        public SimUnit Target;
        public int TargetHardPointId;
        // The two mounts of a pair (WeaponHardPoint.salvoFollower); null for every unpaired mount.
        public SimMount Leader;
        public SimMount Follower;
        // The leader fired and left its target for this mount's next salvo.
        public bool HasQueuedTarget;
        public double AttackRunSeconds;
        public double NextShot => SalvoStart + Shot * Definition.Profile.ShotInterval;

        /// <summary>
        /// WeaponHardPoint.CanStartPairedSalvo in simulated time: the leader waits until its follower can fire right
        /// behind it, and the follower fires on its own only while the leader reloads. A destroyed partner frees the other.
        /// </summary>
        public bool CanStartSalvo(double time)
        {
            if (Leader != null && !Leader.HardPoint.IsDestroyed)
                return HasQueuedTarget || Leader.ReloadEnd > time + TIME_EPSILON;
            if (Follower != null && !Follower.HardPoint.IsDestroyed)
                return !Follower.HasQueuedTarget &&
                       Follower.ReloadEnd <= time + WeaponHardPoint.SALVO_FOLLOW_DELAY + TIME_EPSILON;
            return true;
        }

        public void StartReload() => ReloadEnd = SalvoStart + Definition.Profile.CycleSeconds;

        /// <summary>WeaponComponent.QueueSalvoFollower: a live follower fires at the same hardpoint shortly after the leader.</summary>
        public void QueueFollower()
        {
            if (Follower == null || Follower.HardPoint.IsDestroyed) return;
            Follower.HasQueuedTarget = true;
            Follower.Target = Target;
            Follower.TargetHardPointId = TargetHardPointId;
            Follower.SalvoStart = SalvoStart + WeaponHardPoint.SALVO_FOLLOW_DELAY;
        }

        public void Advance()
        {
            Shot++;
            if (Shot < Definition.Profile.ShotsPerSalvo) return;
            Shot = 0;
            SalvoStart += Math.Max(Definition.Profile.CycleSeconds, AttackRunSeconds);
        }
    }
}
