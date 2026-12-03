using System;
using UnityEngine;
using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Services.Audio
{
    [Serializable]
    public sealed class WeaponFamilyAudioProfile
    {
        [SerializeField] private SfxProfile sfx;

        [SerializeField] private WeaponFamily family;

        public WeaponFamily Family => family;
        public SfxProfile Sfx => sfx;
    }
}
