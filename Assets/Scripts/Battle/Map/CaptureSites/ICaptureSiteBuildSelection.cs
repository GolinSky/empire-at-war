using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSiteBuildSelection
    {
        event Action SelectionChanged;
        CaptureSite SelectedSite { get; }
        Vector2 SelectionScreenPosition { get; }
        bool CanAfford(float price);
        void BuildSelected(SiteFacilityType facilityType);
        void ClearSelection();
    }
}
