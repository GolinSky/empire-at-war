using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public interface IAbilityCasterFacade : IAbilitySlotsFacade
    {
        CombatModifiers Modifiers { get; }
        Vector3 WorldPosition { get; }
        IEntity Entity { get; }
        long IAbilitySlotsFacade.EntityId => Entity.Id;
        IHealthModelObserver Health { get; }
        float RadarRange { get; }
        /// <summary>
        /// Whether the unit picks strikecraft as its own target (automatic ability targets, the next target after a
        /// kill). Ships: only anti-strikecraft escorts (<c>ShipEngagement.PicksStrikecraft</c>); squadrons always.
        /// </summary>
        bool PicksStrikecraft => true;
    }
}
