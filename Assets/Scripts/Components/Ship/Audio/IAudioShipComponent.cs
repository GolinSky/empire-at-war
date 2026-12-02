using System.Collections.Generic;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Entities.Ship.Abilities;
using UnityEngine;
using EmpireAtWar.Models.Health;

namespace EmpireAtWar.Components.Ship.Audio
{
    public interface IAudioShipComponent
    {
        void InitializeAudio(IReadOnlyList<ShipAbilitySlot> abilities);

        void UpdateAudio();

        void ResetShields(IHealthModelObserver health);

        void HandleHealthChanged(IHealthModelObserver health);

        void PlayShieldImpact(Vector3 position);

        void PlayHardPointLost();

        void HandleAbilityChanged();

        void PlayWeaponShot(WeaponProfile profile, Transform muzzle, float shotInterval);

        void PlayHyperSpace();

        void HandleEnemyDetected();
    }
}
