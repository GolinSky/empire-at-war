using System;
using EmpireAtWar.Core;

namespace EmpireAtWar.Platform.Camera.Cinematic
{
    public class CinematicCameraModel : EmpireAtWar.Core.Model, ICinematicCameraModelObserver
    {
        public bool IsActive { get; private set; }

        public event Action<bool> ActiveChanged;

        public void SetActive(bool isActive)
        {
            if (IsActive == isActive) return;
            IsActive = isActive;
            ActiveChanged?.Invoke(isActive);
        }
    }
}
