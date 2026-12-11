using EmpireAtWar.Battle.Orders;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>BattleScope runs: highlight, tactical markers and unit orders, player order input (order kept).</summary>
    public static class OrdersRegistrations
    {
        public static void RegisterHighlight(IContainerBuilder builder, UnitHighlightSettings unitHighlightSettings)
        {
            builder.RegisterInstance(unitHighlightSettings);
            builder.Register<UnitHighlightService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        public static void RegisterMarkersAndOrders(IContainerBuilder builder, UnitOrderSettings unitOrderSettings,
            TacticalMarkerSettings tacticalMarkerSettings)
        {
            builder.RegisterInstance(unitOrderSettings);
            builder.RegisterInstance(tacticalMarkerSettings);
            builder.Register<TacticalMarkerTargets>(Lifetime.Singleton);
            builder.Register<TacticalMarkerRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TacticalMarkerReplies>(Lifetime.Singleton);
            builder.Register<PaceClusterMergeService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FocusFireCaps>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<FocusFireSlots>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UnitOrderGroups>(Lifetime.Singleton);
            builder.Register<UnitOrderService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerCommandHandlers>(Lifetime.Singleton);
        }

        public static void RegisterPlayerInput(IContainerBuilder builder)
        {
            builder.Register<PlayerUnitOrders>(Lifetime.Singleton).As<IPlayerUnitOrders>();
            builder.Register<PendingOrder>(Lifetime.Singleton);
            builder.Register<PlayerOrderInputHandler>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<OrderCursorService>(Lifetime.Singleton).As<IOrderCursorService>();
        }
    }
}
