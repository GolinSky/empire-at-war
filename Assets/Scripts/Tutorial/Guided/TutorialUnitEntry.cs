using System;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Tutorial.Guided
{
    /// <summary>One authored row of a tutorial enemy group: a unit type and how many of it spawn.</summary>
    [Serializable]
    public sealed class TutorialUnitEntry
    {
        [SerializeField] private UnitDefinition unit;
        [SerializeField, Min(1)] private int quantity;

        public UnitTypeId Unit => unit.TypeId;
        public int Quantity => quantity;
    }
}
