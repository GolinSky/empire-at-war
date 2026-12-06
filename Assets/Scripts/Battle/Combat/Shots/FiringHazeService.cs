using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Battle-wide budget for firing haze: drops puffs that are off camera, too small to see, beyond the per-frame
    /// cap or past the shared particle buffer, so heavy fights stay a decoration and never grow the cost.
    /// </summary>
    public sealed class FiringHazeService : IFiringHaze, IInitializable, ILateDisposable, IBattleResettable
    {
        private const int MAX_PUFFS_PER_FRAME = 3;
        private const float MIN_SCREEN_PIXELS = 12f;
        private const float MAX_DRIFT_SPEED = 3f;

        private readonly FiringHazeVfx _prefab;
        private readonly UnityEngine.Camera _camera;
        private readonly Plane[] _planes = new Plane[6];

        private FiringHazeVfx _haze;
        private int _frame = -1;
        private int _puffsThisFrame;
        private int _played;
        private int _skippedOffscreen;
        private int _skippedSmall;
        private int _skippedCap;

        public FiringHazeService(FiringHazeVfx prefab, UnityEngine.Camera camera)
        {
            _prefab = prefab;
            _camera = camera;
        }

        public void Initialize()
        {
            _haze = Object.Instantiate(_prefab);
            _haze.Play();
        }

        public void LateDispose()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Application.isPlaying)
            {
                Debug.Log($"[VfxPools] FiringHaze played={_played} skippedOffscreen={_skippedOffscreen} " +
                    $"skippedSmall={_skippedSmall} skippedCap={_skippedCap}");
            }
#endif
            // In play the unloading battle scene destroys the scene-root haze; only an edit-mode scope must remove it.
            if (!Application.isPlaying && _haze != null)
            {
                Object.DestroyImmediate(_haze.gameObject);
            }
        }

        public bool TryPuff(Vector3 position, float diameter)
        {
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                _puffsThisFrame = 0;
                GeometryUtility.CalculateFrustumPlanes(_camera, _planes);
            }

            if (_puffsThisFrame >= MAX_PUFFS_PER_FRAME || _haze.IsFull)
            {
                _skippedCap++;
                return false;
            }

            if (!IsInView(position, diameter * 0.5f))
            {
                _skippedOffscreen++;
                return false;
            }

            if (VfxScreenSize.Pixels(_camera, position, diameter) < MIN_SCREEN_PIXELS)
            {
                _skippedSmall++;
                return false;
            }

            _puffsThisFrame++;
            _played++;
            _haze.Emit(position, diameter, Random.value * 360f, Random.insideUnitSphere * MAX_DRIFT_SPEED);
            return true;
        }

        public void ResetForSimulation() => _haze.Clear();

        private bool IsInView(Vector3 position, float radius)
        {
            for (int i = 0; i < _planes.Length; i++)
            {
                if (_planes[i].GetDistanceToPoint(position) < -radius)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
