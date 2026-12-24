using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>The <see cref="SkirmishPreset.Create"/> inputs of a saved battle.</summary>
    [Serializable]
    public sealed class SkirmishSetupSave
    {
        [SerializeField] private List<PlayerSlotSave> players = new List<PlayerSlotSave>();
        [SerializeField] private PlanetType planet;
        [SerializeField] private MapSize mapSize;
        [SerializeField] private BattleVictoryCondition victoryCondition;
        [SerializeField] private float startingMoney;
        [SerializeField] private bool superWeapons;
        [SerializeField] private BattleRuleset ruleset;
        [SerializeField] private int mapSeed;
        // Read only: true in saves made while every map had exactly one Merchant Space Dock.
        [SerializeField] private bool hasDock;
        // Missing in saves older than several docks per map: they rebuild with one dock or, older still, with none.
        [SerializeField] private int dockLimit;

        public static SkirmishSetupSave From(BattleDefinition battle) => new SkirmishSetupSave
        {
            players = battle.Slots.Select(PlayerSlotSave.From).ToList(),
            planet = battle.Map.Planet,
            mapSize = battle.Map.Size,
            victoryCondition = battle.VictoryCondition,
            startingMoney = battle.StartingMoney,
            superWeapons = battle.HasFeature(BattleFeatures.SuperWeapons),
            ruleset = battle.Ruleset,
            mapSeed = battle.Map.Seed,
            dockLimit = battle.Map.DockLimit
        };

        public BattleDefinition Rebuild() => SkirmishPreset.Create(players.Select(player => player.ToSlot()).ToArray(),
            planet, mapSize, victoryCondition, startingMoney, superWeapons, ruleset, mapSeed,
            dockLimit > 0 ? dockLimit : hasDock ? 1 : 0).Build();
    }
}
