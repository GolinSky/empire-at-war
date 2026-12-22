using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyTaskForceExecutor"/>'s memory shared by its order pieces: the per-ship assignments and per-state
    /// fields that a change of state and order point resets or that <see cref="EnemyTaskForceExecutor.Execute"/> prunes
    /// for ships that left the group, the main body of the last order and the action reason. Fields one state owns are
    /// cleared by that state's <see cref="EnemyGroupState.Exit"/> (capture, defense); fields several states use are
    /// cleared by the executor. Storage stays here because the states are shared, stateless objects: this memory is
    /// the group's.
    /// </summary>
    internal sealed class EnemyTaskForceMemory
    {
        internal HashSet<IShipEntity> AssignedShips { get; } = new HashSet<IShipEntity>();
        internal Dictionary<IShipEntity, IShipEntity> RallyAnchors { get; } = new Dictionary<IShipEntity, IShipEntity>();
        /// <summary>
        /// Gather point each uncommitted main-force ship was last sent to (W31), and the detour waypoint it still flies
        /// through on the way there; null once it passed it or when it flies straight.
        /// </summary>
        internal Dictionary<IShipEntity, (Vector3 Point, Vector3? Via)> HoldPoints { get; } =
            new Dictionary<IShipEntity, (Vector3, Vector3?)>();
        /// <summary>
        /// Detour waypoint of the group's running transfer or strike approach; null when it flies straight. The leg
        /// belongs to its target, or to its destination without one.
        /// </summary>
        internal (Vector3 Via, Vector3 Destination, IEntity Target)? TransitLeg { get; set; }
        internal Dictionary<IShipEntity, (float Distance, float ImprovedAt)> CaptureApproaches { get; } =
            new Dictionary<IShipEntity, (float, float)>();
        /// <summary>Ships that have been inside the capture circle since the current capture target was set.</summary>
        internal HashSet<IShipEntity> CaptureEntered { get; } = new HashSet<IShipEntity>();
        internal Dictionary<IShipEntity, Vector3> CaptureEscortPoints { get; } = new Dictionary<IShipEntity, Vector3>();
        internal Dictionary<IShipEntity, Vector3> DefensePoints { get; } = new Dictionary<IShipEntity, Vector3>();
        internal Dictionary<IShipEntity, IEntity> DefenseTargets { get; } = new Dictionary<IShipEntity, IEntity>();
        internal Dictionary<IShipEntity, IEntity> StrikeTargets { get; } = new Dictionary<IShipEntity, IEntity>();
        internal Dictionary<IShipEntity, IEntity> OverflowTargets { get; } = new Dictionary<IShipEntity, IEntity>();
        /// <summary>
        /// P0 telemetry: the target each strike or overflow ship was last sent at, and since when. Survives state
        /// changes and <see cref="ForgetShip"/>; pruned only when the ship leaves the group.
        /// </summary>
        internal Dictionary<IShipEntity, (IEntity Target, float Since)> SentTargets { get; } =
            new Dictionary<IShipEntity, (IEntity, float)>();
        /// <summary>P0 telemetry: <c>objectiveSwitch</c> rows the owning group logs and clears after each run.</summary>
        internal List<string> TargetSwitches { get; } = new List<string>();
        internal EnemyAttackTaskForce AttackForce { get; } = new EnemyAttackTaskForce();
        internal BattleSlots StateSlots { get; } = new BattleSlots();
        internal List<IShipEntity> Body { get; } = new List<IShipEntity>();
        internal List<IShipEntity> Stragglers { get; } = new List<IShipEntity>();
        internal HashSet<IShipEntity> BodyMembers { get; } = new HashSet<IShipEntity>();
        /// <summary>Scratch list of ships to drop from a per-ship map; filled and read in one pass.</summary>
        internal List<IShipEntity> LostShips { get; } = new List<IShipEntity>();
        /// <summary>Scratch list of the ships that screen, guard the anchor or hold; filled and read in one pass.</summary>
        internal List<IShipEntity> SupportShips { get; } = new List<IShipEntity>();

        internal string ActionReason { get; set; } = "";
        /// <inheritdoc cref="EnemyTaskForceExecutor.HoldsAtGatherPoint"/>
        internal bool HoldsAtGatherPoint { get; set; }
        /// <inheritdoc cref="EnemyTaskForceExecutor.IsAssemblingCapture"/>
        internal bool IsAssemblingCapture { get; set; }
        internal EnemyStrategicState LastState { get; set; }
        /// <summary>
        /// Bit per <see cref="EnemyStrategicState"/> int: states executed since the last change of order point, whose
        /// <see cref="EnemyGroupState.Exit"/> runs at the next one.
        /// </summary>
        internal int EnteredStates { get; set; }
        // Owned by EnemyCaptureZoneState (with CaptureApproaches, CaptureEntered).
        internal bool HasCaptureTarget { get; set; }
        // Owned by EnemyDefendBaseState (with DefensePoints, DefenseTargets).
        internal IEntity DefenseStation { get; set; }
        internal float NoFiringSince { get; set; } = -1f;
        internal float DefenseAdvance { get; set; }
        // Kept across decisions so anchored guard/attack orders are not re-issued by a one-ship fluctuation.
        internal IShipEntity HeldAnchor { get; set; }
        /// <summary>P4: the main force's landed flagship; the body forms around it in every split. Null without one.</summary>
        internal IShipEntity Leader { get; set; }
        internal bool WasReady { get; set; }
        internal IEntity ReadyTarget { get; set; }
        /// <summary>Retreat anchor of the last retreat order; a new anchor re-orders every ship. Never reset.</summary>
        internal Vector3? RetreatAnchor { get; set; }

        /// <summary>
        /// X4: drops every per-ship assignment, so the next state places the ship afresh instead of trusting an order
        /// another path replaced. <paramref name="keepGathering"/> keeps the rally anchor and hold point that a rally
        /// itself manages.
        /// </summary>
        internal void ForgetShip(IShipEntity ship, bool keepGathering = false)
        {
            AssignedShips.Remove(ship);
            if (!keepGathering)
            {
                HoldPoints.Remove(ship);
                RallyAnchors.Remove(ship);
            }
            StrikeTargets.Remove(ship);
            OverflowTargets.Remove(ship);
            CaptureApproaches.Remove(ship);
            CaptureEntered.Remove(ship);
            CaptureEscortPoints.Remove(ship);
            DefensePoints.Remove(ship);
            DefenseTargets.Remove(ship);
        }

        /// <summary>Battle-formation slots of the ships striking one target; a new target re-slots everyone.</summary>
        internal sealed class BattleSlots
        {
            public IEntity Target { get; set; }
            public Dictionary<IShipEntity, FormationPoint> Offsets { get; } =
                new Dictionary<IShipEntity, FormationPoint>();

            public void Clear()
            {
                Target = null;
                Offsets.Clear();
            }
        }
    }
}
