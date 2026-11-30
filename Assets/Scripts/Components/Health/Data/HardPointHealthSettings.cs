using EmpireAtWar.Entities.Units;
using EmpireAtWar.Mvc;
using UnityEngine;

namespace EmpireAtWar.Models.Health
{
    [CreateAssetMenu(fileName = nameof(HardPointHealthSettings), menuName = "Data/HardPointHealthSettings")]
    public sealed class HardPointHealthSettings : Data
    {
        [SerializeField, Min(1f)] private float budgetRatio = HardPointHealthBudget.DEFAULT_BUDGET_RATIO;
        [Tooltip("Hull share split across station and defend platform hardpoints. Keep above budgetRatio so structures outlast ships.")]
        [SerializeField, Min(1f)] private float structureBudgetRatio = HardPointHealthBudget.DEFAULT_STRUCTURE_BUDGET_RATIO;
        [Tooltip("Indexed by HardPointType.")]
        [SerializeField] private float[] typeWeights = HardPointHealthBudget.DefaultTypeWeights;
        [Tooltip("Indexed by ShipClass.")]
        [SerializeField] private float[] classMinimums = HardPointHealthBudget.DefaultClassMinimums;

        public HardPointHealthBudget CreateBudget() => new HardPointHealthBudget(budgetRatio, structureBudgetRatio, typeWeights, classMinimums);
    }
}
