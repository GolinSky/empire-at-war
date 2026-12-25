using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>One super weapon: its identity and tooltip text. Its strike is a row in <see cref="SuperWeaponData"/>.</summary>
    [Serializable]
    public sealed class SuperWeaponDefinition
    {
        [Tooltip("Stable number in saves, network messages and faction rosters. Never change it.")]
        [SerializeField] private SuperWeaponType superWeaponType;
        [Tooltip("Text id in request ids, logs and the button's tooltip target. Never change it.")]
        [SerializeField] private string key;

        [Header("Tooltip")]
        [Tooltip("One sentence on what a hit does.")]
        [SerializeField] private string effect;
        [SerializeField] private string damageLabel;

        public SuperWeaponType SuperWeaponType => superWeaponType;
        public string Key => key;
        public string Effect => effect;
        public string DamageLabel => damageLabel;
    }
}
