using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    public static class PrefabSpawnBounds
    {
        /// <summary>Bounds of a prefab collider around the spawn pivot, keeping its rotation and scale.</summary>
        public static Bounds GetSpawnBounds(BoxCollider prefab)
        {
            // Entity initialization replaces the prefab position, preserving its rotation and scale.
            Matrix4x4 matrix = Matrix4x4.TRS(Vector3.zero,
                prefab.transform.localRotation, prefab.transform.localScale);
            Bounds bounds = new Bounds(matrix.MultiplyPoint3x4(prefab.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 sign = new Vector3(
                    (corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f,
                    (corner & 4) == 0 ? -1f : 1f);
                bounds.Encapsulate(matrix.MultiplyPoint3x4(
                    prefab.center + Vector3.Scale(prefab.size * 0.5f, sign)));
            }

            return bounds;
        }
    }
}
