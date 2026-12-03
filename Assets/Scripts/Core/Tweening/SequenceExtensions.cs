using DG.Tweening;

namespace EmpireAtWar.Core
{
    public static class SequenceExtensions
    {
        public static bool KillExt(this Sequence sequence)
        {
            sequence?.Kill();
            return sequence != null;
        }
    }
}