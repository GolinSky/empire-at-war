namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>
    /// Frame pacing of loading screens. Several loading steps wait for frames, so a loading screen runs above the
    /// player's own frame cap and without vertical sync; the player's pacing returns when loading ends.
    /// </summary>
    public interface ILoadingFramePacing
    {
        void BeginLoading();

        void EndLoading();
    }
}
