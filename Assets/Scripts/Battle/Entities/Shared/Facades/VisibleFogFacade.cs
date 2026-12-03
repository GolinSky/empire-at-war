using System;

namespace EmpireAtWar.Battle.Entities
{
    public sealed class VisibleFogFacade : IFogVisibilityFacade
    {
        public event Action<bool> VisibilityChanged { add { } remove { } }
        public bool IsHiddenByFog => false;
    }
}
