using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Map
{
    public interface IHazardEffectsView
    {
        void ShowHazardEntry(IEntity entity, SpaceHazardData data);
    }
}
