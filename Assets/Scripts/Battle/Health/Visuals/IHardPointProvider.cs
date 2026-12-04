using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    public interface IHardPointProvider
    {
        HardPointType HardPointType { get; }
        int Id { get; }

        GameObject GameObject { get; }

        void SetId(int id);
    }
}
