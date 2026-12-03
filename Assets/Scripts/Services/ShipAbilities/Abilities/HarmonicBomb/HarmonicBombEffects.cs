using System.Collections.Generic;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Services.Audio;
using EmpireAtWar.Services.Pooling;
using EmpireAtWar.ViewComponents.Weapon;
using UnityEngine;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class HarmonicBombEffects : ITickable, ILateDisposable
    {
        private const int MAX_IDLE_VIEWS = 8;

        private readonly IVisionService _vision;
        private readonly ILocalPlayer _localPlayer;
        private readonly IWorldSfxService _sfx;
        private readonly UnityEngine.Camera _camera;
        private readonly Plane[] _planes = new Plane[6];
        private readonly List<HarmonicBombVfx> _active = new List<HarmonicBombVfx>();
        private ViewPool<HarmonicBombVfx> _pool;
        private SfxProfile _detonation;

        public HarmonicBombEffects(IVisionService vision, ILocalPlayer localPlayer, IWorldSfxService sfx,
            UnityEngine.Camera camera)
        {
            _vision = vision;
            _localPlayer = localPlayer;
            _sfx = sfx;
            _camera = camera;
        }

        public HarmonicBombVfx Drop(Vector3 position, float fuse, float radius, HarmonicBombVfx prefab)
        {
            if (_pool == null)
            {
                _pool = new ViewPool<HarmonicBombVfx>(prefab, view => view.gameObject.SetActive(false),
                    "Harmonic Bombs", MAX_IDLE_VIEWS);
                _detonation = prefab.Detonation;
            }
            HarmonicBombVfx marker = _pool.Get();
            marker.ShowMarker(position, fuse, radius);
            UpdateVisibility(marker);
            _active.Add(marker);
            return marker;
        }

        public void Detonate(HarmonicBombVfx marker, float radius, PlayerId owner, Vector3 position)
        {
            marker.BeginBlast(radius);
            _sfx.TryPlayOneShot(owner, _detonation, position);
        }

        public void Tick()
        {
            if (_active.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(_camera, _planes);
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                HarmonicBombVfx view = _active[i];
                if (!view.Advance(Time.deltaTime))
                {
                    UpdateVisibility(view);
                    continue;
                }
                _active.RemoveAt(i);
                _pool.Release(view);
            }
        }

        private void UpdateVisibility(HarmonicBombVfx view)
        {
            bool visible = _vision.IsAreaVisible(_localPlayer.Id, view.transform.position, view.VisibilityRadius);
            view.SetVisible(visible);
            // The distortion copies the frame each frame it is on screen, so only a seen wave in the camera's view counts.
            ShockwaveVfx shockwave = view.Shockwave;
            shockwave.SetOnScreen(visible && shockwave.IsRefracting &&
                                  GeometryUtility.TestPlanesAABB(_planes, shockwave.Bounds));
        }

        public void Clear()
        {
            if (_pool == null) return;
            _sfx.StopOneShots(_detonation);
            foreach (HarmonicBombVfx view in _active) _pool.Release(view);
            _active.Clear();
            _pool.Dispose();
            _pool = null;
        }

        public void LateDispose() => Clear();
    }
}
