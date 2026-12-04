using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Vision
{
    /// <summary>
    /// Visible hostiles per viewer, rebuilt at most every <see cref="REFRESH_SECONDS"/>. Callers ask only when a
    /// ship has nothing left to fight, so the entity scan is shared by every ship that asks in the same interval.
    /// </summary>
    public sealed class TeamContactService : ITeamContacts
    {
        private const float REFRESH_SECONDS = 0.5f;

        private readonly IEntityLocator _entities;
        private readonly IVisionService _vision;
        private readonly IPlayerRelations _relations;
        private readonly BattleClock _clock;
        private readonly Dictionary<PlayerId, Snapshot> _snapshots = new Dictionary<PlayerId, Snapshot>();

        public TeamContactService(IEntityLocator entities, IVisionService vision, IPlayerRelations relations,
            BattleClock clock)
        {
            _entities = entities;
            _vision = vision;
            _relations = relations;
            _clock = clock;
        }

        public void FillVisibleHostiles(PlayerId viewer, Vector3 center, float radius, List<IEntity> results)
        {
            if (!_snapshots.TryGetValue(viewer, out Snapshot snapshot))
            {
                snapshot = new Snapshot();
                _snapshots.Add(viewer, snapshot);
            }
            if (_clock.Elapsed - snapshot.BuiltAt >= REFRESH_SECONDS) Rebuild(viewer, snapshot);

            float radiusSquared = radius * radius;
            foreach (IEntity entity in snapshot.Hostiles)
            {
                if (entity.Status.IsDestroyed) continue;
                Vector3 offset = entity.GetFacade<IEntityTransformFacade>().Transform.position - center;
                offset.y = 0f;
                if (offset.sqrMagnitude <= radiusSquared) results.Add(entity);
            }
        }

        private void Rebuild(PlayerId viewer, Snapshot snapshot)
        {
            snapshot.BuiltAt = _clock.Elapsed;
            snapshot.Hostiles.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                if (!_relations.IsHostile(viewer, entity.Owner) || entity.Status.IsDestroyed ||
                    !entity.Status.HasUnits || entity.IsCloaked() ||
                    !entity.TryGetFacade(out IVisionFootprintFacade footprint) ||
                    !_vision.IsVisible(viewer, footprint)) continue;
                snapshot.Hostiles.Add(entity);
            }
        }

        private sealed class Snapshot
        {
            public float BuiltAt = float.NegativeInfinity;
            public readonly List<IEntity> Hostiles = new List<IEntity>();
        }
    }
}
