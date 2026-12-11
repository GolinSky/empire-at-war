using UnityEngine;

namespace EmpireAtWar.Sandbox.ShipAvoidance
{
    /// <summary>A ship drawn as its navigation circle plus a bar that shows where the bow points.</summary>
    public sealed class SandboxShipView : MonoBehaviour
    {
        private static readonly int COLOR_ID = Shader.PropertyToID("_BaseColor");
        private const float FOOTPRINT_ALPHA = 0.35f;

        [SerializeField] private Transform footprint;
        [SerializeField] private Transform hull;
        [SerializeField] private MeshRenderer footprintRenderer;
        [SerializeField] private MeshRenderer hullRenderer;

        private MaterialPropertyBlock _block;

        public void Bind(SandboxShipClass shipClass)
        {
            _block = new MaterialPropertyBlock();
            float diameter = shipClass.Radius * 2f;
            // The cylinder mesh is 2 units tall, the cube 1.
            footprint.localScale = new Vector3(diameter, shipClass.HullHeight * 0.5f, diameter);
            hull.localScale = new Vector3(shipClass.Radius * 0.5f, shipClass.HullHeight, diameter);
        }

        public void Show(Vector3 position, float heading, Color color)
        {
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, heading, 0f));
            _block.SetColor(COLOR_ID, color);
            hullRenderer.SetPropertyBlock(_block);
            color.a = FOOTPRINT_ALPHA;
            _block.SetColor(COLOR_ID, color);
            footprintRenderer.SetPropertyBlock(_block);
        }
    }
}
