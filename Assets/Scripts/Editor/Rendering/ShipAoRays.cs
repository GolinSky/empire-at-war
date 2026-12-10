using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Casts a fixed set of hemisphere rays per texel in batched jobs and reports AO (1 = open, 0 = fully occluded).
    /// Hits count with a linear falloff over the ray length. Each texel's ray set is rotated by its own angle so the
    /// fixed pattern turns into noise instead of banding.
    /// </summary>
    public sealed class ShipAoRays
    {
        private const int MIN_COMMANDS_PER_JOB = 512;

        private readonly PhysicsScene _physics;
        private readonly Vector3[] _directions;
        private readonly float _length;
        private readonly float _startOffset;
        // Not readonly: writing a NativeArray element through a readonly struct field does not compile.
        private NativeArray<RaycastCommand> _commands;
        private NativeArray<RaycastHit> _hits;
        private readonly QueryParameters _query = new QueryParameters(Physics.AllLayers, false, QueryTriggerInteraction.Ignore, true);
        private readonly List<int> _texels = new List<int>();
        private ShipAoTexels _target;
        private int _rayCount;

        public ShipAoRays(PhysicsScene physics, Vector3[] directions, float length, float startOffset,
            NativeArray<RaycastCommand> commands, NativeArray<RaycastHit> hits)
        {
            _physics = physics;
            _directions = directions;
            _length = length;
            _startOffset = startOffset;
            _commands = commands;
            _hits = hits;
        }

        public void Begin(ShipAoTexels target)
        {
            Flush();
            _target = target;
        }

        public void Add(int texel, Vector3 position, Vector3 normal)
        {
            if (_rayCount + 2 * _directions.Length > _commands.Length)
            {
                Flush();
            }

            Vector3 helper = Mathf.Abs(normal.y) < 0.99f ? Vector3.up : Vector3.right;
            Vector3 tangent = Vector3.Cross(helper, normal).normalized;
            Vector3 bitangent = Vector3.Cross(normal, tangent);
            float angle = Hash(texel) * 2f * Mathf.PI;
            Vector3 rotatedTangent = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle);
            Vector3 rotatedBitangent = Vector3.Cross(normal, rotatedTangent);
            // Both sides: imported shells are single-sided and some normals face into the hull.
            for (int side = 1; side >= -1; side -= 2)
            {
                Vector3 sideNormal = normal * side;
                Vector3 origin = position + sideNormal * _startOffset;
                foreach (Vector3 local in _directions)
                {
                    Vector3 direction = rotatedTangent * local.x + rotatedBitangent * local.y + sideNormal * local.z;
                    _commands[_rayCount++] = new RaycastCommand(_physics, origin, direction, _query, _length);
                }
            }
            _texels.Add(texel);
        }

        public void Flush()
        {
            if (_rayCount == 0)
            {
                return;
            }

            RaycastCommand.ScheduleBatch(_commands.GetSubArray(0, _rayCount), _hits.GetSubArray(0, _rayCount),
                MIN_COMMANDS_PER_JOB).Complete();
            int ray = 0;
            foreach (int texel in _texels)
            {
                float front = SideOpenness(ref ray);
                float back = SideOpenness(ref ray);
                // The more open side is the outside: a flipped normal must not read as a buried face.
                _target.Add(texel, Mathf.Max(front, back));
            }
            _texels.Clear();
            _rayCount = 0;
        }

        private float SideOpenness(ref int ray)
        {
            float occluded = 0f;
            for (int i = 0; i < _directions.Length; i++, ray++)
            {
                // Default (missed) hits keep distance 0; a real hit starts past the surface offset.
                float distance = _hits[ray].distance;
                if (distance > 0f)
                {
                    occluded += 1f - distance / _length;
                }
            }
            return 1f - occluded / _directions.Length;
        }

        private static float Hash(int value)
        {
            uint bits = (uint)value * 747796405u + 2891336453u;
            bits = ((bits >> (int)((bits >> 28) + 4u)) ^ bits) * 277803737u;
            bits = (bits >> 22) ^ bits;
            return bits / 4294967296f;
        }
    }
}
