namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The assault gate of one <see cref="EnemyStrategicContextBuilder.Build"/> and the terms the snapshot reads.</summary>
    internal readonly struct EnemyAssaultGateResult
    {
        public EnemyAssaultGateResult(bool endGame, bool allyAssault, bool skipsCenter, bool canAssault)
        {
            EndGame = endGame;
            AllyAssault = allyAssault;
            SkipsCenter = skipsCenter;
            CanAssault = canAssault;
        }

        /// <summary>S4: a main force in the end-game situation.</summary>
        public bool EndGame { get; }
        /// <summary>S6: the main force joins allied human ships at a hostile station.</summary>
        public bool AllyAssault { get; }
        /// <summary>The end game or an allied assault skips the center and zone-majority terms.</summary>
        public bool SkipsCenter { get; }
        public bool CanAssault { get; }
    }
}
