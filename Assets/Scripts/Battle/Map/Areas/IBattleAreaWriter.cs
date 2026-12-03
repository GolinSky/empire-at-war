using UnityEngine;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    public interface IBattleAreaWriter
    {
        void Register(BattleAreaLayer layer, PlayerId owner, Transform source, float radius);

        void Unregister(BattleAreaLayer layer, Transform source);
    }
}
