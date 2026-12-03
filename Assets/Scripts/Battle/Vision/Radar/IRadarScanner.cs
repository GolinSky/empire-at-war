using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Vision
{
    public interface IRadarScanner
    {
        PlayerId Owner { get; }

        float Range { get; }

        float Delay { get; }

        Vector3 ScanCenter { get; }

        void ApplyScan(IReadOnlyList<IEntity> detectedEnemies);
    }
}
