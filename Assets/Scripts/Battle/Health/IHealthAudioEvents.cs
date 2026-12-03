using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    public interface IHealthAudioEvents
    {
        event Action<Vector3> ShieldImpacted;
        event Action HealthRestored;
    }
}
