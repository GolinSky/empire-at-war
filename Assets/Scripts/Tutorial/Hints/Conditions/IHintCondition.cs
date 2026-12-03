using System;

namespace EmpireAtWar.Tutorial.Hints
{
    /// <summary>Latches once its event happens; disposing stops listening.</summary>
    public interface IHintCondition : IDisposable
    {
        bool IsMet { get; }
    }
}
