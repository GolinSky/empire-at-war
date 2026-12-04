using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Tutorial.Hints
{
    public sealed class OrderIssuedHintCondition : IHintCondition
    {
        private readonly IUnitOrderService _orders;
        private readonly ILocalPlayer _player;
        private readonly UnitOrderAction[] _actions;

        public bool IsMet { get; private set; }

        public OrderIssuedHintCondition(IUnitOrderService orders, ILocalPlayer player, params UnitOrderAction[] actions)
        {
            _orders = orders;
            _player = player;
            _actions = actions;
            _orders.OrderIssued += HandleOrderIssued;
        }

        private void HandleOrderIssued(UnitOrder order)
        {
            if (System.Array.IndexOf(_actions, order.Action) >= 0 && _player.IsLocal(order.Issuer)) IsMet = true;
        }

        public void Dispose() => _orders.OrderIssued -= HandleOrderIssued;
    }
}
