using UnityEngine;
using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Platform.Audio
{
    public interface IShipSfxService
    {
        bool TryPlayOneShot(ShipSfxHandle ship, SfxProfile sfx, Vector3 position);

        bool TryPlayShieldImpact(ShipSfxHandle ship, Vector3 position);

        bool TryPlayWeaponShot(ShipSfxHandle ship, WeaponProfile weapon, Transform muzzle, float shotInterval);

        bool TryHoldLoop(ShipSfxHandle ship, SfxProfile loop, Vector3 position, float volumeScale, float pitch);

        bool TryHoldEngine(ShipSfxHandle ship, SfxProfile loop, Vector3 position, float volumeScale, float pitch);

        bool TryPlayVoice(AudioClip clip, bool interruptChatter = false);

        void TryPlayAlarmVoice(ShipVoiceSet voices);

        void ReleaseShip(ShipSfxHandle ship, SfxProfile explosion = null, Vector3 position = default);
    }
}
