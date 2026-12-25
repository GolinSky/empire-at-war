using System;
using EmpireAtWar.Battle.Abilities;
using UnityEngine;

namespace EmpireAtWar.Platform.Audio
{
    /// <summary>The announcements of one super weapon.</summary>
    [Serializable]
    public sealed class SuperWeaponSfx
    {
        [SerializeField] private SuperWeaponType superWeapon;
        [Tooltip("The charge starts building.")]
        [SerializeField] private AudioClip bought;
        [Tooltip("The charge can be fired.")]
        [SerializeField] private AudioClip available;
        [SerializeField] private AudioClip firing;

        public SuperWeaponType SuperWeapon => superWeapon;
        public AudioClip Bought => bought;
        public AudioClip Available => available;
        public AudioClip Firing => firing;
    }
}
