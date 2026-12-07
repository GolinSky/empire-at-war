using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using EmpireAtWar.Battle.Navigation;
using UnityEngine;
using BattleSlots = EmpireAtWar.Battle.EnemyAi.EnemyTaskForceMemory.BattleSlots;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Battle-formation slots around an attack target (a new target re-slots everyone, joining ships get slots of their
    /// own) and the carrier stand-off behind the gun line. One per <see cref="EnemyStrikeOrders"/>; the slot memory
    /// lives in the <see cref="BattleSlots"/> passed in, the lists here are scratch.
    /// </summary>
    internal sealed class EnemyBattleFormation
    {
        private readonly List<FormationPoint> _positions = new List<FormationPoint>();
        private readonly List<float> _radii = new List<float>();
        private readonly List<FormationPoint> _destinations = new List<FormationPoint>();
        private readonly List<IShipEntity> _newSlotShips = new List<IShipEntity>();

        internal List<Vector3> BattleOffsets(BattleSlots slots, IReadOnlyList<IShipEntity> ships,
            int count, IEntity target) => BattleOffsets(slots, ships, count, target, out _);

        internal List<Vector3> BattleOffsets(BattleSlots slots, IReadOnlyList<IShipEntity> ships,
            int count, IEntity target, out bool rebuilt)
        {
            Dictionary<IShipEntity, FormationPoint> battleOffsets = slots.Offsets;
            bool rebuild = slots.Target != target;
            if (rebuild)
            {
                battleOffsets.Clear();
            }
            // A new target re-slots everyone; ships joining the same target only get slots of their own, so
            // ships already engaged keep their orders.
            _positions.Clear();
            _radii.Clear();
            _newSlotShips.Clear();
            for (int i = 0; i < count; i++)
            {
                if (battleOffsets.ContainsKey(ships[i]))
                {
                    continue;
                }

                _newSlotShips.Add(ships[i]);
                _positions.Add(ToPoint(ships[i].WorldPosition));
                _radii.Add(ships[i].NavigationRadius);
            }
            if (_newSlotShips.Count > 0)
            {
                SurroundFormation.CalculateDestinations(_positions, _radii,
                    default, _destinations,
                    target.TryGetFacade(out INavigationFootprintFacade footprint)
                        ? footprint.NavigationRadius : 0f);
                for (int i = 0; i < _newSlotShips.Count; i++)
                {
                    battleOffsets.Add(_newSlotShips[i], _destinations[i]);
                }
            }
            rebuilt = rebuild;
            slots.Target = target;
            List<Vector3> offsets = new List<Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                FormationPoint offset = battleOffsets[ships[i]];
                offsets.Add(ToVector(offset));
            }
            return offsets;
        }

        /// <summary>
        /// Carriers attack from the gun line's side of the target at their own weapon range, behind the gun ships,
        /// instead of a close battle-formation slot. The attack order keeps the target for their guarding bombers.
        /// </summary>
        /// <param name="strikeShips">The strike ships; <paramref name="offsets"/>[i] belongs to strikeShips[i].</param>
        internal static void ApplyCarrierStandoff(EnemyStrategicContext context, IEntity target,
            List<IShipEntity> strikeShips, List<Vector3> offsets)
        {
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 gunLine = Vector3.zero;
            int gunShips = 0;
            foreach (IShipEntity ship in strikeShips)
            {
                if (EnemyStrikeOrders.IsCarrier(context, ship))
                {
                    continue;
                }

                gunLine += ship.WorldPosition;
                gunShips++;
            }
            for (int i = 0; i < strikeShips.Count; i++)
            {
                IShipEntity ship = strikeShips[i];
                if (!EnemyStrikeOrders.IsCarrier(context, ship))
                {
                    continue;
                }

                float weaponRange = context.Receivers[ship].GetFacade<IUnitCombatObserverFacade>().WeaponRange;
                // Without guns the attack state cannot judge range; the carrier keeps its formation slot.
                if (weaponRange <= 0f)
                {
                    continue;
                }

                Vector3 side = (gunShips > 0 ? gunLine / gunShips : ship.WorldPosition) - targetPosition;
                side.y = 0f;
                if (side.sqrMagnitude <= Mathf.Epsilon)
                {
                    continue;
                }

                float targetRadius = target.TryGetFacade(out INavigationFootprintFacade footprint)
                    ? footprint.NavigationRadius : 0f;
                offsets[i] = side.normalized * (targetRadius + ship.NavigationRadius + weaponRange);
            }
        }
    }
}
