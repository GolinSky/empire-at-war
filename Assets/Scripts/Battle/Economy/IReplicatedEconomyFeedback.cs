using EmpireAtWar.Platform.Audio;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Shows economy feedback the host sent for this client's own player.</summary>
    public interface IReplicatedEconomyFeedback
    {
        void ShowReplicated(FactionFeedbackKind kind, UnitRequest request, int stationLevel);
    }
}
