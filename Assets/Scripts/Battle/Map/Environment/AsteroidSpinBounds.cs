using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Culling bounds for rocks that AsteroidRotation.hlsl spins around their local Y axis.</summary>
    public static class AsteroidSpinBounds
    {
        /// <summary>Returns the local box that contains <paramref name="local"/> at every spin angle.</summary>
        public static Bounds Calculate(Bounds local)
        {
            float x = Mathf.Abs(local.center.x) + local.extents.x;
            float z = Mathf.Abs(local.center.z) + local.extents.z;
            float reach = Mathf.Sqrt(x * x + z * z);
            return new Bounds(new Vector3(0f, local.center.y, 0f), new Vector3(reach, local.extents.y, reach) * 2f);
        }
    }
}
