using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Pace clusters for one order: groups the order's units so they travel at a shared speed.
    /// </summary>
    internal sealed class OrderPaceClusters
    {
        private readonly UnitOrderSettings _settings;
        private readonly IMapObstacleContactProvider _obstacles;
        private readonly PaceClusterMergeService _mergeService;
        private readonly List<ObstacleContact> _obstacleBuffer = new List<ObstacleContact>();
        private readonly List<PaceMemberCandidate> _paceCandidates = new List<PaceMemberCandidate>();
        private readonly List<PaceCluster> _createdClusters = new List<PaceCluster>();
        private readonly Func<System.Numerics.Vector2, System.Numerics.Vector2, bool> _isSegmentClear;
        private int _nextOrderId;

        public OrderPaceClusters(UnitOrderSettings settings, IMapObstacleContactProvider obstacles,
            PaceClusterMergeService mergeService)
        {
            _settings = settings;
            _obstacles = obstacles;
            _mergeService = mergeService;
            _isSegmentClear = IsSegmentClear;
        }

        public PaceCluster[] ForMove(IReadOnlyList<IEntity> entities, IReadOnlyList<IMoveFacade> commands)
        {
            if (commands.Count < 2) return null;
            _paceCandidates.Clear();
            for (int i = 0; i < commands.Count; i++)
            {
                Vector3 pos = commands[i].WorldPosition;
                _paceCandidates.Add(new PaceMemberCandidate(
                    new System.Numerics.Vector2(pos.x, pos.z),
                    commands[i].NavigationRadius,
                    commands[i].PaceSpeed,
                    entities[i].IsSquadron()));
            }
            return BuildClusters();
        }

        public PaceCluster[] ForAttack(IReadOnlyList<IEntity> receivers, Vector3 target)
        {
            _paceCandidates.Clear();
            foreach (IEntity receiver in receivers)
            {
                if (!IsAlive(receiver) || !receiver.TryGetFacade(out IAttackFacade attack)) continue;
                Vector3 pos = attack.WorldPosition;
                _paceCandidates.Add(new PaceMemberCandidate(
                    new System.Numerics.Vector2(pos.x, pos.z),
                    attack.NavigationRadius,
                    attack.PaceSpeed,
                    receiver.IsSquadron()));
            }
            return BuildClusters(target);
        }

        public PaceCluster[] ForAttackMove(IReadOnlyList<IEntity> entities,
            IReadOnlyList<IAttackMoveFacade> commands, Vector3 target)
        {
            if (commands.Count < 2) return null;
            _paceCandidates.Clear();
            for (int i = 0; i < commands.Count; i++)
            {
                Vector3 pos = commands[i].WorldPosition;
                _paceCandidates.Add(new PaceMemberCandidate(
                    new System.Numerics.Vector2(pos.x, pos.z),
                    commands[i].NavigationRadius,
                    commands[i].PaceSpeed,
                    entities[i].IsSquadron()));
            }
            return BuildClusters(target);
        }

        // A target point marks clusters already near it as unpaced (attack and attack-move orders).
        private PaceCluster[] BuildClusters(Vector3? target = null)
        {
            if (_paceCandidates.Count < 2) return null;
            _obstacleBuffer.Clear();
            _obstacles.CopyContacts(_obstacleBuffer);
            _createdClusters.Clear();
            int orderId = ++_nextOrderId;
            PaceCluster[] clusters = PaceClusterBuilder.Build(
                _paceCandidates,
                orderId,
                _settings.PaceTuning,
                _obstacleBuffer.Count > 0 ? _isSegmentClear : null,
                _createdClusters,
                target.HasValue
                    ? new System.Numerics.Vector2(target.Value.x, target.Value.z)
                    : (System.Numerics.Vector2?)null);
            if (_createdClusters.Count > 0) _mergeService.RegisterRange(_createdClusters);
            return clusters;
        }

        private bool IsSegmentClear(System.Numerics.Vector2 from, System.Numerics.Vector2 to) =>
            ShipAvoidancePlanner.IsSegmentClear(
                new Vector3(from.X, 0f, from.Y),
                new Vector3(to.X, 0f, to.Y),
                _obstacleBuffer, 0f, 0f, 0f);

        private static bool IsAlive(IEntity entity) =>
            !entity.Status.IsDestroyed && entity.Status.HasUnits;
    }
}
