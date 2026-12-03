using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Services.Diagnostics
{
    public interface ICrashContext
    {
        void BeginBattle(GameMode mode, MapType map, PlanetType planet, FactionType faction);
        void UpdateBattle(BattleState state, float seconds, int unitCount);
        void EndBattle();
    }
}
