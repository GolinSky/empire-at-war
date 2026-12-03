using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    [CreateAssetMenu(fileName = nameof(EconomyData), menuName = "Data/Economy Data")]
    public class EconomyData : Data, IStartingMoneyData
    {
        [field: SerializeField] public float IncomeDelay { get; private set; }

        [field: Header("Skirmish starting credits")]
        [field: SerializeField] public float MinStartingMoney { get; private set; } = 5000f;
        [field: SerializeField] public float MaxStartingMoney { get; private set; } = 30000f;
        [field: SerializeField] public float DefaultStartingMoney { get; private set; } = 12000f;
    }
}
