namespace EmpireAtWar.Tutorial.Hints
{
    /// <summary>Whether hint cards may show. Conditions keep listening while this is off.</summary>
    public interface IHintVisibility
    {
        bool IsOn { get; }
    }
}
