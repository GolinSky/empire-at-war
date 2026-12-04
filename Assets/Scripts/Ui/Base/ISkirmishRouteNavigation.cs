namespace EmpireAtWar.Ui.Base
{
    public interface ISkirmishRouteNavigation
    {
        void RegisterRoute(
            SkirmishUiRoutePosition position,
            ISkirmishUiRoute route);

        void UnregisterRoute(
            SkirmishUiRoutePosition position,
            ISkirmishUiRoute route);

        void SetRouteActive(
            SkirmishUiRoutePosition position,
            bool isActive);
    }
}
