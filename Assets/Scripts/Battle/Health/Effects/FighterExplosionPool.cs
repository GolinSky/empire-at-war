using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>
    /// One set of fighter death explosions shared by every squadron, so squadron views no longer carry an
    /// explosion per fighter. An explosion in the local player's fog of war is not drawn.
    /// </summary>
    public sealed class FighterExplosionPool : IFighterExplosionPool, IInitializable, ILateDisposable
    {
        private const int PREWARM_COUNT = 16;
        // A fighter's footprint: the explosion is drawn when vision reaches any part of it.
        private const float REVEAL_RADIUS = 5f;

        private readonly ExplosionVfx _prefab;
        private readonly IVisionService _visionService;
        private readonly ILocalPlayer _localPlayer;
        private readonly List<ExplosionVfx> _explosions = new List<ExplosionVfx>();

        private Transform _root;

        public FighterExplosionPool(ExplosionVfx prefab, IVisionService visionService, ILocalPlayer localPlayer)
        {
            _prefab = prefab;
            _visionService = visionService;
            _localPlayer = localPlayer;
        }

        public void Initialize()
        {
            _root = new GameObject(nameof(FighterExplosionPool)).transform;
            for (int i = 0; i < PREWARM_COUNT; i++)
            {
                Create();
            }
        }

        public void LateDispose()
        {
            // In play the unloading battle scene destroys the scene-root pool in no guaranteed order; only an edit-mode
            // scope, which has no scene unload, must remove it.
            if (!Application.isPlaying && _root != null) Object.DestroyImmediate(_root.gameObject);
        }

        public void Play(Vector3 position, float size)
        {
            ExplosionVfx explosion = TakeIdle();
            explosion.transform.position = position;
            explosion.transform.localScale = _prefab.transform.localScale * size;
            bool isHidden = !_visionService.IsAreaVisible(_localPlayer.Id, position, REVEAL_RADIUS * size);
            foreach (Renderer explosionRenderer in explosion.Renderers)
            {
                explosionRenderer.forceRenderingOff = isHidden;
            }

            explosion.Play();
        }

        public void Clear()
        {
            foreach (ExplosionVfx explosion in _explosions) explosion.Clear();
        }

        private ExplosionVfx TakeIdle()
        {
            foreach (ExplosionVfx explosion in _explosions)
            {
                if (!explosion.IsPlaying) return explosion;
            }

            return Create();
        }

        private ExplosionVfx Create()
        {
            ExplosionVfx explosion = Object.Instantiate(_prefab, _root);
            _explosions.Add(explosion);
            return explosion;
        }
    }
}
