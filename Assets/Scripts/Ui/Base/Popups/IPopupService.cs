namespace EmpireAtWar.Ui.Base.Popups
{
    public interface IPopupService
    {
        PopupHandle Open(IPopupController controller);
        void Close(PopupHandle handle);
        bool IsOpen(PopupHandle handle);
    }
}
