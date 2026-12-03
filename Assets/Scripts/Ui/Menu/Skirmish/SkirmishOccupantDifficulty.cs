using System;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    /// <summary>The one map between the parallel <see cref="SkirmishSlotOccupant"/> AI rows and <see cref="EnemyAiDifficulty"/>.</summary>
    public static class SkirmishOccupantDifficulty
    {
        public static EnemyAiDifficulty ToDifficulty(SkirmishSlotOccupant occupant)
        {
            return occupant switch
            {
                SkirmishSlotOccupant.AiEasy => EnemyAiDifficulty.Easy,
                SkirmishSlotOccupant.AiHard => EnemyAiDifficulty.Hard,
                SkirmishSlotOccupant.AiUltraHard => EnemyAiDifficulty.UltraHard,
                // The human has no AI level; Medium keeps shared map tuning neutral.
                _ => EnemyAiDifficulty.Medium
            };
        }

        public static SkirmishSlotOccupant ToOccupant(EnemyAiDifficulty difficulty) => difficulty switch
        {
            EnemyAiDifficulty.Easy => SkirmishSlotOccupant.AiEasy,
            EnemyAiDifficulty.Medium => SkirmishSlotOccupant.AiMedium,
            EnemyAiDifficulty.Hard => SkirmishSlotOccupant.AiHard,
            EnemyAiDifficulty.UltraHard => SkirmishSlotOccupant.AiUltraHard,
            _ => throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, null)
        };
    }
}
