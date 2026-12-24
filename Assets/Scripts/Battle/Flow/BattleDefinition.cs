using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class BattleDefinition
    {
        public GameMode Mode { get; }
        public MapSpec Map { get; }
        public IReadOnlyList<BattlePlayer> Players { get; }
        public IReadOnlyList<PlayerSlot> Slots { get; }
        public BattleFeatures Features { get; }
        public BattleVictoryCondition VictoryCondition { get; }
        public float StartingMoney { get; }
        public SurvivalSettings Survival { get; }
        public SimulationSetup Simulation { get; }
        public int InitialStationLevel { get; }
        public BattleRuleset Ruleset { get; }
        public IReadOnlyList<BattlePlayer> Humans { get; }

        public BattleDefinition(GameMode mode, MapSpec map, IReadOnlyList<BattlePlayer> players,
            BattleFeatures features, BattleVictoryCondition victoryCondition, float startingMoney,
            SurvivalSettings survival = null, SimulationSetup simulation = null, int initialStationLevel = 1,
            BattleRuleset ruleset = BattleRuleset.Standard)
        {
            Mode = mode;
            Map = map;
            // Each player keeps only the features the whole battle enables.
            Players = System.Array.AsReadOnly(players
                .Select(player => new BattlePlayer(player.Slot, player.Role, player.Features & features,
                    player.ProductionHostId)).ToArray());
            Slots = System.Array.AsReadOnly(players.Select(player => player.Slot).ToArray());
            Humans = System.Array.AsReadOnly(Players.Where(player => player.Role == PlayerRole.Human).ToArray());
            Features = features;
            VictoryCondition = victoryCondition;
            StartingMoney = startingMoney;
            Survival = survival;
            Simulation = simulation;
            InitialStationLevel = initialStationLevel;
            Ruleset = ruleset;
        }

        /// <summary>Players fight (any mode but Battle Simulation, where two AI fleets are watched).</summary>
        public bool IsPlayerMatch => Mode != GameMode.BattleSimulation;

        /// <summary>Offline skirmish of AI players only: the local player watches without a slot.</summary>
        public bool IsSpectated => Mode == GameMode.Skirmish && Humans.Count == 0;

        public BattlePlayer GetPlayer(PlayerId id) => Players[id.Index];
        /// <summary>The player whose production bases <paramref name="player"/> buys from.</summary>
        public BattlePlayer GetProductionHost(BattlePlayer player) => GetPlayer(player.ProductionHostId);
        public bool HasFeature(BattleFeatures feature) => (Features & feature) == feature;

        /// <summary>The map keeps its capture sites. Players build mines and platforms on them, so both must be on.</summary>
        public bool HasCaptureSites => HasFeature(
            BattleFeatures.CaptureSites | BattleFeatures.MiningSites | BattleFeatures.DefendPlatforms);

        /// <summary>The same battle without the features the game does not use (<see cref="GameFeaturesData"/>).</summary>
        public BattleDefinition LimitedTo(BattleFeatures available) => (Features & ~available) == 0
            ? this
            : new BattleDefinition(Mode, Map, Players, Features & available, VictoryCondition, StartingMoney, Survival,
                Simulation, InitialStationLevel, Ruleset);
    }
}
