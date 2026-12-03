namespace EmpireAtWar.Platform.Audio
{
    public interface IUiSfxService
    {
        void RequestClick();
        void RequestSelect(UiSelectSfx kind);
    }
}
