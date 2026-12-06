using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Shows the drifting pebbles, dust haze and rings of a map's asteroid fields as one baked mesh.</summary>
    public sealed class AsteroidFieldAmbience : MonoBehaviour
    {
        // Fixed so a map always gets the same decoration; the layout already varies per match.
        private const int SEED = 7919;

        [SerializeField] private MeshFilter meshFilter;
        [SerializeField] private MeshRenderer fieldRenderer;

        private Mesh _mesh;

        public void Configure(IReadOnlyList<AsteroidField> fields)
        {
            ReleaseMesh();
            _mesh = AsteroidFieldAmbienceMesh.Create(fields, SEED);
            meshFilter.sharedMesh = _mesh;
            fieldRenderer.enabled = _mesh.vertexCount > 0;
        }

        private void OnDestroy() => ReleaseMesh();

        private void ReleaseMesh()
        {
            if (_mesh == null)
            {
                return;
            }

            meshFilter.sharedMesh = null;
            // EditMode (map previews, tests) cannot use deferred destruction.
            if (Application.isPlaying)
            {
                Destroy(_mesh);
            }
            else
            {
                DestroyImmediate(_mesh);
            }

            _mesh = null;
        }
    }
}
