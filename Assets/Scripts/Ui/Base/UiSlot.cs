namespace EmpireAtWar.Ui.Base
{
    /// <summary>Where a screen is parented on creation. Each screen declares its own slot (<see cref="BaseUi.Slot"/>).</summary>
    public enum UiSlot
    {
        Default,
        Dynamic,
        Feedback,
        Modal,
        Tooltip,
        Economy,
        FactionContent,
        ShipContent,
        MiniMap,
        BuildPipeline,
        Contextual,
        EndGame,
        Fade
    }
}
