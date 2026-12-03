using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Services.Audio
{
    public interface IMenuFactionSfxService
    {
        void PlaySelection(FactionType faction);
    }
}
