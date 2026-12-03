using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Entities.Map.Hazards;

namespace EmpireAtWar.Services.Hazards
{
    public interface IHazardEffectsView
    {
        void ShowHazardEntry(IEntity entity, SpaceHazardData data);
    }
}
