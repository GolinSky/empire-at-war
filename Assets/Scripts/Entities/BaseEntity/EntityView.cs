using UnityEngine;

namespace EmpireAtWar.Entities.BaseEntity
{
    public abstract class EntityView : MonoBehaviour
    {
        [SerializeField] private EntityBindings bindings;

        public EntityBindings Bindings => bindings;
    }
}
