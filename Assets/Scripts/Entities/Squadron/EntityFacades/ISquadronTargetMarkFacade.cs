using EmpireAtWar.Entities.BaseEntity;

namespace EmpireAtWar.Entities.Squadrons.EntityFacades
{
    /// <summary>Lets order feedback mark a squadron on its own icon when it is attacked.</summary>
    public interface ISquadronTargetMarkFacade : IEntityFacade
    {
        void PlayAttackMark();
    }
}
