using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>Lets order feedback mark a squadron on its own icon when it is attacked.</summary>
    public interface ISquadronTargetMarkFacade : IEntityFacade
    {
        void PlayAttackMark();
    }
}
