using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Field rock spun by its shader. Pads the renderers' culling bounds, which Unity does not serialize.</summary>
    public sealed class SpinningAsteroid : MonoBehaviour
    {
        [SerializeField] private MeshRenderer[] renderers;

        private void Awake()
        {
            foreach (MeshRenderer meshRenderer in renderers)
            {
                meshRenderer.localBounds = AsteroidSpinBounds.Calculate(meshRenderer.localBounds);
            }
        }
    }
}
