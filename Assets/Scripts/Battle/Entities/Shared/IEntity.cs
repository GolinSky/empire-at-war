using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Entities
{
    public interface IEntity
    {
        long Id { get; }
        IEntityStatus Status { get; }

        PlayerId Owner { get; }

        bool TryGetFacade<TFacade>(out TFacade entityFacade) where TFacade : IEntityFacade;

        TFacade GetFacade<TFacade>() where TFacade : IEntityFacade;
    }
}
