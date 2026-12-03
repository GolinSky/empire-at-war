namespace EmpireAtWar.Core
{
    public interface ISlowTickService
    {
        void Add(ISlowTickable tickable);

        void Remove(ISlowTickable tickable);
    }
}
