using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IAudioShipComponent
    {
        void InitializeAudio(IReadOnlyList<ShipAbilitySlot> abilities);

        void UpdateAudio();

        void ResetShields(IHealthModelObserver health);

        void HandleHealthChanged(IHealthModelObserver health);

        void PlayShieldImpact(Vector3 position);

        void PlayHardPointLost();
        void PlayDestruction(ShipClass shipClass);

        void HandleAbilityChanged();

        void PlayWeaponShot(WeaponProfile profile, Transform muzzle, float shotInterval);

        void PlayHyperSpace();

        void HandleEnemyDetected();
    }
}
