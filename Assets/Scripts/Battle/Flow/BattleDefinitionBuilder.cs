using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class BattleDefinitionBuilder
    {
        public GameMode Mode { get; set; } = GameMode.Skirmish;
        public MapSpec Map { get; set; } = new MapSpec(MapType.Full, KnownPlanets.CORUSCANT, MapSize.Small);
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
