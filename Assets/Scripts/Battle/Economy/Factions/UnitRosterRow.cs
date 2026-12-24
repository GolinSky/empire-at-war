using System;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>One unit a faction builds and what the faction pays for it.</summary>
    [Serializable]
    public sealed class UnitRosterRow<TDefinition> where TDefinition : UnitDefinition
    {
        [SerializeField] private TDefinition unit;
        [SerializeField] private FactionData data;

        public TDefinition Unit => unit;
        public FactionData Data => data;
    }
}
