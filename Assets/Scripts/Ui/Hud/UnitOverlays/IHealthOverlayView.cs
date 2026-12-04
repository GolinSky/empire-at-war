using UnityEngine;

namespace EmpireAtWar.Ui.Hud.UnitOverlays
{
    public interface IHealthOverlayView
    {
        bool IsAvailable { get; }

        void SetValues(float armorPercentage, float shieldPercentage);

        void Show(Vector2 screenPosition);

        void Hide();
    }
}
