using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    public static class SkirmishPreset
    {
        /// <param name="dockLimit"><see cref="MapSpec.NO_DOCK_LIMIT"/> for every new battle; a saved battle passes its
        /// own <see cref="MapSpec.DockLimit"/>.</param>
        public static BattleDefinitionBuilder Create(IReadOnlyList<PlayerSlot> players, PlanetType planet,
            MapSize size, BattleVictoryCondition victoryCondition, float startingMoney, bool superWeapons,
            BattleRuleset ruleset, int mapSeed, int dockLimit)
        {
            BattleDefinitionBuilder builder = new BattleDefinitionBuilder
            {
                Map = new MapSpec(MapType.Full, planet, size, mapSeed, dockLimit),
                VictoryCondition = victoryCondition,
                StartingMoney = startingMoney,
                Features = superWeapons ? BattleFeatures.All : BattleFeatures.All & ~BattleFeatures.SuperWeapons,
                Ruleset = ruleset
            };
            foreach (PlayerSlot slot in players)
                builder.Players.Add(new BattlePlayer(slot,
                    slot.IsAi ? PlayerRole.AiOpponent : PlayerRole.Human, BattleFeatures.All));
            return builder;
        }

        /// <summary>A fresh seed for a new battle; a loaded battle reuses its saved seed instead.</summary>
        public static int NewMapSeed() => Guid.NewGuid().GetHashCode();

        public static BattleDefinition Default(GameDefaultsData defaults) => Create(new[]
        {
            new PlayerSlot(new PlayerId(0), new TeamId(0), defaults.SkirmishPlayerFaction,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0),
            new PlayerSlot(new PlayerId(1), new TeamId(1), defaults.SkirmishOpponentFaction,
                PlayerController.Ai, EnemyAiDifficulty.Medium, 1)
        }, defaults.SkirmishPlanet, MapSize.Small, BattleVictoryCondition.DestroyEnemyFleet, 1000f, true,
            BattleRuleset.Standard, NewMapSeed(), MapSpec.NO_DOCK_LIMIT).Build();
    }
}
