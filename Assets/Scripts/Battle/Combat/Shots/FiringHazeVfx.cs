using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// One world-space particle system shared by every firing unit. Its fixed particle buffer is the pool: puffs are
    /// emitted into it, never spawned as objects, so the whole haze is one renderer.
    /// </summary>
    public sealed class FiringHazeVfx : MonoBehaviour
    {
        [SerializeField] private ParticleSystem particles;

        private ParticleSystem.EmitParams _emitParams;

        public bool IsFull => particles.particleCount >= particles.main.maxParticles;

        public void Play() => particles.Play();

        public void Emit(Vector3 position, float diameter, float rotation, Vector3 drift)
        {
            _emitParams.position = position;
            _emitParams.startSize = diameter;
            _emitParams.rotation = rotation;
            _emitParams.velocity = drift;
            _emitParams.applyShapeToPosition = false;
            particles.Emit(_emitParams, 1);
        }

        public void Clear() => particles.Clear();
    }
}
