namespace EmpireAtWar.Platform.Camera.Cinematic
{
    /// <summary>Shows or hides the battle HUD; the cinematic camera hides it while a shot runs.</summary>
    public interface IHudVisibility
    {
        void SetHudVisible(bool isVisible);
    }
}
