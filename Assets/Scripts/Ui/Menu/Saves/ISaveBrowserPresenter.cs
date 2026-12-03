namespace EmpireAtWar.Ui.Menu
{
    public interface ISaveBrowserPresenter
    {
        void Close();
        void SelectSave(int index);
        void RemoveSave(int index);
    }
}
