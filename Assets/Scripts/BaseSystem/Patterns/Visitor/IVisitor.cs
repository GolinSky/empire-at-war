namespace EmpireAtWar.Patterns.Visitor
{
    //todo:review - do we need that gof pattern
    public interface IVisitor<T>
    {
        void Handle(T handler);
    }
}
