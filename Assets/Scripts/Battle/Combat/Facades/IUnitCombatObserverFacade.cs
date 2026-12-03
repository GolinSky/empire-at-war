using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Combat
{
    public interface IUnitCombatObserverFacade : IEntityFacade
    {
        float WeaponRange { get; }
        float RadarRange { get; }
        IEntity Target { get; }
        bool IsAttacking(IEntity target);
    }
}
