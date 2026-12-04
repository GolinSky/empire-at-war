using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Entities
{
    public interface IBattleMarker : ISelectableMarker
    {
        void PlayAttackMark();
    }
}
