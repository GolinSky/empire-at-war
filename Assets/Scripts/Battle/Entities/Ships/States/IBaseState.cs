namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IBaseState
    {
        bool IsComplete { get; }

        void Enter();

        void Tick(float deltaTime);

        void Exit();
    }
}
