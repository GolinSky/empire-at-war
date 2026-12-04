namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IShipState
    {
        bool IsComplete { get; }

        void Enter();

        void Tick(float deltaTime);

        void Exit();
    }
}
