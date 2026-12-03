using EmpireAtWar.Models.Players;

namespace EmpireAtWar.Battle.Entities
{
    public interface IViewEntity
    {
        long Id { get; }
        PlayerId Owner { get; }
    }
}
