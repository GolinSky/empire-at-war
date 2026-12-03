using EmpireAtWar.Core;

namespace EmpireAtWar.Entities.CinematicCamera.Model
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
