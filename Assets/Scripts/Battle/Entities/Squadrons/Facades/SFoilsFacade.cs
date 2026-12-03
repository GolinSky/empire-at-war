
namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public sealed class SFoilsFacade : ISFoilsFacade
    {
        public SFoilsModel Model { get; }
        public SFoilsFacade(SFoilsModel model) { Model = model; }
    }
}
