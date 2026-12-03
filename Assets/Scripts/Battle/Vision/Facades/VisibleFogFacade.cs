using EmpireAtWar.Battle.Entities;
using System;

namespace EmpireAtWar.Battle.Vision
{
    public sealed class VisibleFogFacade : IFogVisibilityFacade
    {
        public event Action<bool> VisibilityChanged { add { } remove { } }
        public bool IsHiddenByFog => false;
    }
}
