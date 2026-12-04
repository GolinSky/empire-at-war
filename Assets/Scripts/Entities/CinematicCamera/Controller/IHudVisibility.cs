namespace EmpireAtWar.Entities.CinematicCamera.Controller
{
    /// <summary>Shows or hides the battle HUD; the cinematic camera hides it while a shot runs.</summary>
    public interface IHudVisibility
    {
        void SetHudVisible(bool isVisible);
    }
}
