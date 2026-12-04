using System.Numerics;

namespace EmpireAtWar.Platform.Camera.Cinematic
{
    public readonly struct CinematicSelection
    {
        public CinematicCandidate Target { get; }
        public Vector3 FocusOffset { get; }

        public CinematicSelection(CinematicCandidate target, Vector3 focusOffset)
        {
            Target = target;
            FocusOffset = focusOffset;
        }
    }
}
