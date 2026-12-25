using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class BattleDefinitionBuilder
    {
        public GameMode Mode { get; set; } = GameMode.Skirmish;
        /// <summary>Required: every preset names its own map.</summary>
        public MapSpec Map { get; set; }
        public List<BattlePlayer> Players { get; } = new List<BattlePlayer>();
        public BattleFeatures Features { get; set; } = BattleFeatures.All;
        public BattleVictoryCondition VictoryCondition { get; set; }
        public float StartingMoney { get; set; } = 1000f;
        public SurvivalSettings Survival { get; set; }
        public SimulationSetup Simulation { get; set; }
        public int InitialStationLevel { get; set; } = 1;
        public BattleRuleset Ruleset { get; set; } = BattleRuleset.Standard;

        public BattleDefinition Build()
        {
            BattleDefinition definition = new BattleDefinition(Mode, Map, Players, Features,
                VictoryCondition, StartingMoney, Survival, Simulation, InitialStationLevel, Ruleset);
            BattleDefinitionRules.Validate(definition);
            return definition;
        }
    }
}
