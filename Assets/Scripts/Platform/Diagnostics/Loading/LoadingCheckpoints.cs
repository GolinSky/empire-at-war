using System.Diagnostics;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// The calls game code makes for the loading capture. Release players compile them away; without a loading tour
    /// each one is a null check. Main thread only.
    /// </summary>
    public static class LoadingCheckpoints
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Set once by the loading tour; null in every other session.</summary>
        internal static LoadingTransitionCapture Capture { get; set; }
#endif

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Mark(LoadingCheckpoint checkpoint)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Capture != null)
            {
                Capture.Mark(checkpoint);
            }
#endif
        }

        /// <summary>The loading cover starts to lift: ends the battle load and starts the reveal window.</summary>
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void MarkRevealStarted()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Capture != null)
            {
                Capture.StartReveal();
            }
#endif
        }

        /// <summary>The main thread starts to block on an unfinished asset load.</summary>
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void BeginBlockingWait()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Capture != null)
            {
                Capture.BeginBlockingWait();
            }
#endif
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void EndBlockingWait()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Capture != null)
            {
                Capture.EndBlockingWait();
            }
#endif
        }
    }
}
