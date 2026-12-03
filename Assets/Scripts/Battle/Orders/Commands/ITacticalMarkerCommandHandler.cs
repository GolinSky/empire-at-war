namespace EmpireAtWar.Battle.Orders
{
    public interface ITacticalMarkerCommandHandler
    {
        bool TryPlace(PlaceMarkerCommand command);
    }
}
