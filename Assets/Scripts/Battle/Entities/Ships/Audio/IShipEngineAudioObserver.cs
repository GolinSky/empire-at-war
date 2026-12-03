
namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IShipEngineAudioObserver
    {
        MovementPhase Phase { get; }
        float Speed { get; }
    }
}
