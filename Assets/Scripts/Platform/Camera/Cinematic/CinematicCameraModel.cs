using EmpireAtWar.Core;

namespace EmpireAtWar.Platform.Camera.Cinematic
{
    public class CinematicCameraModel : EmpireAtWar.Core.Model, ICinematicCameraModelObserver
    {
        public bool IsActive { get; private set; }

        public void SetActive(bool isActive)
        {
            IsActive = isActive;
        }
    }
}
