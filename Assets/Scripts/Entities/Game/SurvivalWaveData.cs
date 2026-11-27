using EmpireAtWar.Mvc;
using UnityEngine;

namespace EmpireAtWar.Entities.Game
{
    [CreateAssetMenu(fileName = nameof(SurvivalWaveData), menuName = "Data/Battles/Survival Waves")]
    public sealed class SurvivalWaveData : Data
    {
        [SerializeField] private float firstPreparationSeconds = 120f;
        [SerializeField] private float preparationSeconds = 60f;
        [Tooltip("Extra share of every wave entry per defender beyond the first (co-op human or AI ally).")]
        [SerializeField] private float extraDefenderWaveShare = 0.5f;
        public float FirstPreparationSeconds => firstPreparationSeconds;
        public float PreparationSeconds => preparationSeconds;

        /// <summary>A wave entry's unit count for <paramref name="defenders"/> defending players, rounded up.</summary>
        public int ScaleQuantity(int quantity, int defenders) =>
            Mathf.CeilToInt(quantity * (1f + extraDefenderWaveShare * (defenders - 1)));
    }
}
