using UnityEngine;

namespace EmpireAtWar.ViewComponents.Health
{
    /// <summary>
    /// Contact spots on one shield shell. A hit near a live spot refreshes it instead of taking a new slot,
    /// so sustained fire and beams keep one steady spot and a full buffer never evicts a spot mid-animation.
    /// </summary>
    public sealed class ShieldImpactBuffer
    {
        public const int CAPACITY = 8;
        // A hit within this fraction of a spot's radius (world units) joins that spot.
        private const float MERGE_RADIUS_RATIO = 0.75f;

        // xyz: shell-local contact point, w: time the spot appeared.
        private readonly Vector4[] _impacts = new Vector4[CAPACITY];
        // x: world-unit radius, y: time of the latest hit on the spot.
        private readonly Vector4[] _params = new Vector4[CAPACITY];

        public int Count { get; private set; }

        public Vector3 GetPosition(int index) => _impacts[index];
        public float GetStartTime(int index) => _impacts[index].w;
        public float GetRadius(int index) => _params[index].x;
        public float GetLastHitTime(int index) => _params[index].y;

        public float MaxRadius
        {
            get
            {
                float max = 0f;
                for (int i = 0; i < Count; i++) max = Mathf.Max(max, _params[i].x);
                return max;
            }
        }

        /// <param name="axes">Shell world scale per local axis, so merge distances are in world units.</param>
        public void Add(Vector3 localPosition, float radius, float now, Vector3 axes)
        {
            int nearest = -1;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < Count; i++)
            {
                float distance = Vector3.Scale(localPosition - (Vector3)_impacts[i], axes).magnitude;
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearest = i;
            }

            bool merges = nearest >= 0 &&
                nearestDistance <= MERGE_RADIUS_RATIO * Mathf.Max(radius, _params[nearest].x);
            if (merges || Count == CAPACITY)
            {
                _params[nearest] = new Vector4(Mathf.Max(radius, _params[nearest].x), now, 0f, 0f);
                return;
            }

            _impacts[Count] = new Vector4(localPosition.x, localPosition.y, localPosition.z, now);
            _params[Count] = new Vector4(radius, now, 0f, 0f);
            Count++;
        }

        /// <summary>Drops spots whose latest hit is at least <paramref name="fadeDuration"/> old.</summary>
        public void Prune(float now, float fadeDuration)
        {
            int live = 0;
            for (int i = 0; i < Count; i++)
            {
                if (now - _params[i].y >= fadeDuration) continue;
                _impacts[live] = _impacts[i];
                _params[live] = _params[i];
                live++;
            }
            Count = live;
        }

        public void Clear() => Count = 0;

        public void WriteTo(MaterialPropertyBlock properties, int impactsId, int paramsId, int countId)
        {
            properties.SetVectorArray(impactsId, _impacts);
            properties.SetVectorArray(paramsId, _params);
            properties.SetInt(countId, Count);
        }
    }
}
