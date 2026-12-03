using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    public abstract class EntityView : MonoBehaviour
    {
        [SerializeField] private EntityBindings bindings;

        public EntityBindings Bindings => bindings;
    }
}
