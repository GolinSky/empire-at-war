using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>
    /// Prewarmed one-shot blasts on hull hits. Same pooling, anchor following and fog hiding as hardpoint
    /// explosions, with its own prefab variants, played in turn. Decides whether a blast plays: never for units hidden by fog, off
    /// camera or too small on screen, and never beyond <see cref="HullBlastLimits"/>; it never grows the pool.
    /// </summary>
    public sealed class HullScorchBlastPool : IHullScorchBlastPool, IInitializable, ITickable, ILateDisposable
    {
        // Unit intervals stretch once more than this share of MaxActive is in use; at full use they double.
        private const float LOAD_SHARE = 0.5f;

        // One pool per blast variant; MaxActive is shared across them, and blasts take turns between variants.
        private readonly HardPointExplosionPool[] _pools;
        private readonly float[] _prefabSizes;
        private readonly HullBlastLimits _limits;
        private readonly UnityEngine.Camera _camera;
        private readonly Plane[] _planes = new Plane[6];

        private int _nextVariant;
        private int _frame = -1;
        private int _startsThisFrame;
        private int _played;
        private int _skippedFog;
        private int _skippedOffscreen;
        private int _skippedSmall;
        private int _skippedCap;

        public HullScorchBlastPool(ExplosionVfx[] prefabs, UnityEngine.Camera camera, HullBlastLimits limits)
        {
            int prewarmPerVariant = Mathf.CeilToInt(limits.MaxActive / (float)prefabs.Length);
            _pools = new HardPointExplosionPool[prefabs.Length];
            _prefabSizes = new float[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                _pools[i] = new HardPointExplosionPool(prefabs[i], camera, prewarmPerVariant);
                _prefabSizes[i] = prefabs[i].StartSize;
            }

            _limits = limits;
            _camera = camera;
        }

        public float UnitInterval =>
            _limits.UnitInterval * Mathf.Max(1f, InUseCount / (_limits.MaxActive * LOAD_SHARE));

        private int InUseCount
        {
            get
            {
                int inUse = 0;
                foreach (HardPointExplosionPool pool in _pools) inUse += pool.InUseCount;
                return inUse;
            }
        }

        public void Initialize()
        {
            foreach (HardPointExplosionPool pool in _pools) pool.Initialize();
        }

        public void Tick()
        {
            foreach (HardPointExplosionPool pool in _pools) pool.Tick();
        }

        public void LateDispose()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Application.isPlaying)
                Debug.Log($"[VfxPools] HullBlasts played={_played} skippedFog={_skippedFog} " +
                    $"skippedOffscreen={_skippedOffscreen} skippedSmall={_skippedSmall} skippedCap={_skippedCap}");
#endif
            foreach (HardPointExplosionPool pool in _pools) pool.LateDispose();
        }

        public bool TryPlay(Transform anchor, Vector3 worldOffset, IFogVisibilityFacade fogVisibility, float scale)
        {
            if (fogVisibility != null && fogVisibility.IsHiddenByFog)
            {
                _skippedFog++;
                return false;
            }

            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                _startsThisFrame = 0;
                GeometryUtility.CalculateFrustumPlanes(_camera, _planes);
            }

            int variant = NextIdleVariant();
            if (_startsThisFrame >= _limits.MaxStartsPerFrame || variant < 0 || InUseCount >= _limits.MaxActive)
            {
                _skippedCap++;
                return false;
            }

            Vector3 position = anchor.position + worldOffset;
            float diameter = _prefabSizes[variant] * scale;
            if (!IsInView(position, diameter * 0.5f))
            {
                _skippedOffscreen++;
                return false;
            }

            if (VfxScreenSize.Pixels(_camera, position, diameter) < _limits.MinScreenPixels)
            {
                _skippedSmall++;
                return false;
            }

            _startsThisFrame++;
            _played++;
            _nextVariant = (variant + 1) % _pools.Length;
            _pools[variant].Play(anchor, fogVisibility, scale, anchor.InverseTransformVector(worldOffset), null);
            return true;
        }

        public void Clear()
        {
            foreach (HardPointExplosionPool pool in _pools) pool.Clear();
        }

        // The variant whose turn it is, or the next one with an idle blast; -1 when every variant is in use.
        private int NextIdleVariant()
        {
            for (int i = 0; i < _pools.Length; i++)
            {
                int variant = (_nextVariant + i) % _pools.Length;
                if (_pools[variant].IdleCount > 0) return variant;
            }
            return -1;
        }

        private bool IsInView(Vector3 position, float radius)
        {
            for (int i = 0; i < _planes.Length; i++)
            {
                if (_planes[i].GetDistanceToPoint(position) < -radius) return false;
            }
            return true;
        }
    }
}
