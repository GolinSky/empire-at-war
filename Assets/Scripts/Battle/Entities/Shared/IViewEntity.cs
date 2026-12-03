using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Entities
{
    public interface IViewEntity
    {
        long Id { get; }
        PlayerId Owner { get; }
    }
}
