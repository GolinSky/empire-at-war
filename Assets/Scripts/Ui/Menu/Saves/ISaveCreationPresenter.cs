namespace EmpireAtWar.Ui.Menu
{
    /// <summary>Save-as-new and naming actions; only the save route offers them.</summary>
    public interface ISaveCreationPresenter
    {
        void SaveAsNew();
        void ConfirmName(string name);
        void CancelName();
    }
}
