using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class IonPulseVfx : MonoBehaviour
    {
        private const int SEGMENTS = 64;
        [SerializeField] private LineRenderer wave;
        [SerializeField] private IonStunFieldVfx ionStunField;

        private float _radius = -1f;

        public void Show(Vector3 position, Vector3 direction, float radius)
        {
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            if (_radius == radius) return;

            _radius = radius;
            wave.positionCount = SEGMENTS;
            for (int i = 0; i < SEGMENTS; i++)
            {
                float angle = i * Mathf.PI * 2f / SEGMENTS;
                wave.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }

            // Configure expands these bounds. Keep the arcs inside the ring with a shallow depth.
            ionStunField.Configure(new Bounds(Vector3.zero, new Vector3(1.3f, 1.3f, 0.3f) * radius));
            ionStunField.SetActive(true);
        }

        /// <summary>Hides the ring and arcs for the ability effect pool; the next <see cref="Show"/> draws both again.</summary>
        public void Release()
        {
            _radius = -1f;
            wave.positionCount = 0;
            ionStunField.Hide();
        }
    }
}
