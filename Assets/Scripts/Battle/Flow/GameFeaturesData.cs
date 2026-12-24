using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// The optional parts this game uses. A part switched off here is off in every battle: it is not built, sold, used by
    /// the AI or loaded. A battle can switch off more, never less.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(GameFeaturesData), menuName = "Data/Game Features")]
    public sealed class GameFeaturesData : Data
    {
        [Tooltip("Capture sites also need Mining Sites and Defend Platforms: players build those on them.")]
        [SerializeField] private BattleFeatures enabled = BattleFeatures.All;

        public BattleFeatures Enabled => enabled;
    }
}
