using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEngine;

namespace EmpireAtWar.Tutorial.Guided
{
    /// <summary>One authored row of a tutorial enemy group: a unit type and how many of it spawn.</summary>
    [Serializable]
    public sealed class TutorialUnitEntry
    {
        [SerializeField] private bool isSquadron;
        [SerializeField] private int unitId;
        [SerializeField, Min(1)] private int quantity;

        public UnitTypeId Unit => isSquadron ? UnitTypeId.Squadron((SquadronType)unitId) : UnitTypeId.Ship((ShipType)unitId);
        public int Quantity => quantity;
    }
}
