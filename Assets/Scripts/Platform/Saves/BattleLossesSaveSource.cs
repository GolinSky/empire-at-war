using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>Saves and restores the battle's loss counts (registered where BattleLossTracker was a save source).</summary>
    public sealed class BattleLossesSaveSource : IBattleSaveSource
    {
        private readonly BattleLossTracker _losses;

        public BattleLossesSaveSource(BattleLossTracker losses) => _losses = losses;

        public void Capture(BattleSave save)
        {
            save.PlayerLosses = _losses.GetPlayerLosses();
            save.EnemyLosses = _losses.GetEnemyLosses();
        }

        public void RestoreBeforeUnits(BattleSave save) => _losses.Restore(save.PlayerLosses, save.EnemyLosses);

        public void RestoreAfterUnits(BattleRestoreContext context)
        {
        }
    }
}
