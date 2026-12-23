using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>How much the enemy AI wants the Merchant Space Dock as a capture objective.</summary>
    [CreateAssetMenu(fileName = nameof(EnemyDockSettings), menuName = "Data/AI/EnemyDockSettings")]
    public sealed class EnemyDockSettings : Data
    {
        [Tooltip("Priority of a dock the AI's team does not hold, in travel distance (a free mine is worth 300).")]
        [SerializeField, Min(0f)] private float priorityBonus = 300f;
        [Tooltip("Priority instead while a fleet job has no regular ship and only the dock sells one.")]
        [SerializeField, Min(0f)] private float neededPriorityBonus = 900f;
        [Tooltip("Seconds the higher priority stays after its reason ended, so the target does not flip.")]
        [SerializeField, Min(0f)] private float neededHoldSeconds = 60f;

        public float PriorityBonus => priorityBonus;
        public float NeededPriorityBonus => neededPriorityBonus;
        public float NeededHoldSeconds => neededHoldSeconds;
    }
}
