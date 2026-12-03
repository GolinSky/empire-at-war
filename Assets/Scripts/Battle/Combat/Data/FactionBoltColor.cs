using System;
using UnityEngine;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Combat
{
    [Serializable]
    public sealed class FactionBoltColor
    {
        [SerializeField] private FactionType faction;
        [SerializeField] private Color color = Color.white;

        public FactionType Faction => faction;
        public Color Color => color;
    }
}
