using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>A unit's own bolt color for every weapon of one family.</summary>
    [Serializable]
    public sealed class FamilyBoltColor
    {
        [SerializeField] private WeaponFamily family;
        [SerializeField] private Color color = Color.white;

        public WeaponFamily Family => family;
        public Color Color => color;
    }
}
