using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Pooled range rings and the active hull emitters of running gravity wells. Emitters off the battle camera stop
    /// spawning particles until they return to view.
    /// </summary>
    public sealed class GravityWellEffects : ITickable, ILateDisposable
    {
        private const int MAX_IDLE_VIEWS = 4;

        private readonly IPlayerRelations _relations;
        private readonly IMatchSession _session;
        private readonly UnityEngine.Camera _camera;
        private readonly Plane[] _planes = new Plane[6];
        private readonly List<IGravityWellEmitterFacade> _emitters = new List<IGravityWellEmitterFacade>();
        // One pool per ring prefab (gravity well, sensor jamming): a pooled ring keeps its prefab's colors.
        private readonly Dictionary<GravityWellRingVfx, ViewPool<GravityWellRingVfx>> _pools =
            new Dictionary<GravityWellRingVfx, ViewPool<GravityWellRingVfx>>();
        private readonly Dictionary<GravityWellRingVfx, ViewPool<GravityWellRingVfx>> _shown =
            new Dictionary<GravityWellRingVfx, ViewPool<GravityWellRingVfx>>();

        public GravityWellEffects(IPlayerRelations relations, IMatchSession session, UnityEngine.Camera camera)
        {
            _relations = relations;
            _session = session;
            _camera = camera;
        }

        public GravityWellRingVfx Show(GravityWellRingVfx prefab, PlayerId owner, Transform caster, float radius,
            ISelectionModelObserver selection)
        {
            if (!_pools.TryGetValue(prefab, out ViewPool<GravityWellRingVfx> pool))
            {
                pool = new ViewPool<GravityWellRingVfx>(prefab, ring => ring.Hide(), prefab.name + " Rings",
                    MAX_IDLE_VIEWS);
                _pools.Add(prefab, pool);
            }
            GravityWellRingVfx view = pool.Get();
            _shown.Add(view, pool);
            bool hostile = !_session.LocalPlayerId.IsNone && _relations.IsHostile(_session.LocalPlayerId, owner);
            view.Show(caster, radius, hostile, selection);
            return view;
        }

        public void Hide(GravityWellRingVfx view)
        {
            ViewPool<GravityWellRingVfx> pool = _shown[view];
            _shown.Remove(view);
            pool.Release(view);
        }

        public void StartEmitter(IGravityWellEmitterFacade emitter)
        {
            _emitters.Add(emitter);
            emitter.SetEmitting(true);
        }

        public void StopEmitter(IGravityWellEmitterFacade emitter)
        {
            _emitters.Remove(emitter);
            emitter.SetEmitting(false);
        }

        public void Tick()
        {
            if (_emitters.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(_camera, _planes);
            for (int i = 0; i < _emitters.Count; i++)
                _emitters[i].SetOnScreen(GeometryUtility.TestPlanesAABB(_planes, _emitters[i].CullBounds));
        }

        public void LateDispose()
        {
            _emitters.Clear();
            _shown.Clear();
            foreach (ViewPool<GravityWellRingVfx> pool in _pools.Values) pool.Dispose();
            _pools.Clear();
        }
    }
}
