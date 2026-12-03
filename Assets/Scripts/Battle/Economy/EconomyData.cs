using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    [CreateAssetMenu(fileName = nameof(EconomyData), menuName = "Data/Economy Data")]
    public class EconomyData : Data
    {
        [field: SerializeField] public float IncomeDelay { get; private set; }
    }
}
