using System;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Whether the local player's fog of war currently hides the entity.</summary>
    public interface IFogVisibilityFacade : IEntityFacade
    {
        event Action<bool> VisibilityChanged;
        bool IsHiddenByFog { get; }
    }
}
