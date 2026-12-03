using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Plays an explosion sized to the entity's current hull, without destroying it.</summary>
    public interface IUnitExplosionFacade : IEntityFacade
    {
        void PlayExplosion(UnitExplosionKind kind);
    }
}
