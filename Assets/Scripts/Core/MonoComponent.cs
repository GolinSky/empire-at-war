using UnityEngine;

namespace EmpireAtWar.Core
{
    public interface IMonoComponent
    {
        void Release();
    }

    public abstract class MonoComponent<TModel>: MonoBehaviour, IMonoComponent
        where TModel : Model
    {
        protected TModel Model { get; private set; }

        protected void SetModel(TModel model)
        {
            Model = model;
        }

        public virtual void Release()
        {
        }
    }
}
