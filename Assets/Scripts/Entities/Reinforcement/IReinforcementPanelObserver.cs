using System;

namespace EmpireAtWar.Ui.Hud.Economy
{
    /// <summary>Reports that the reinforcement panel opened; read-only.</summary>
    public interface IReinforcementPanelObserver
    {
        event Action Opened;

        bool IsOpen { get; }
    }
}
