namespace EmpireAtWar.Mvc
{
    public abstract class Controller
    {
    }

    public abstract class Controller<TModel> : Controller where TModel : IModel
    {
        protected TModel Model { get; }

        protected Controller(TModel model)
        {
            Model = model;
        }
    }
}
