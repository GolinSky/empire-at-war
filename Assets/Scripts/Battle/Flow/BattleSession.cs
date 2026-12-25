using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Saves;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// The battle to start or resume, kept for the whole application (project scope). It is readable before the
    /// battle scope exists: the scene preload and BattleScope read it. GameFlow sets the pending save only when loading;
    /// starting a battle or leaving to the menu clears it; startup's restore step consumes it.
    /// </summary>
    public sealed class BattleSession : IModel, IGameModelObserver
    {
        /// <summary>The project scope sets the default skirmish before anything reads it.</summary>
        public BattleDefinition Battle { get; set; }
        /// <summary>What this game uses at all; every started or loaded battle is limited to it.</summary>
        public BattleFeatures GameFeatures { get; set; } = BattleFeatures.All;
        /// <summary>False when the game has super weapons switched off: setup screens then do not offer them.</summary>
        public bool HasSuperWeapons => (GameFeatures & BattleFeatures.SuperWeapons) != 0;
        public BattleSave PendingBattleSave { get; set; }
        public string PendingLoadError { get; set; }
        /// <summary>What loading changed to fit the save to current unit data; the battle HUD shows it once.</summary>
        public IReadOnlyList<string> PendingLoadNotes { get; set; } = Array.Empty<string>();
        public GameMode GameMode => Battle.Mode;
        public PlanetType PlanetType => Battle.Map.Planet;
        public MapSize MapSize => Battle.Map.Size;
        public IReadOnlyList<PlayerSlot> Players => Battle.Slots;
        public BattleVictoryCondition VictoryCondition => Battle.VictoryCondition;
        public float StartingMoney => Battle.StartingMoney;
    }
}
