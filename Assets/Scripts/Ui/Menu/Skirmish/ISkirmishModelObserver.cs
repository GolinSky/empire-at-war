using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    public interface ISkirmishModelObserver
    {
        event Action Changed;

        IReadOnlyList<SkirmishSlotSetup> Slots { get; }
        int TeamCount { get; }
        int ActivePlayerCount { get; }
        int ActiveTeamCount { get; }
        PlanetType Planet { get; }
        MapSize MapSize { get; }
        BattleVictoryCondition VictoryCondition { get; }
        float MinStartingMoney { get; }
        float MaxStartingMoney { get; }
        float StartingMoney { get; }
        bool CanStart { get; }
        bool SuperWeapons { get; }
        BattleRuleset Ruleset { get; }

        bool IsOnline { get; }
        bool IsHost { get; }
        int LocalMemberId { get; }
        bool CanEditSettings { get; }
        int HumanCount { get; }
        int ReadyHumanCount { get; }
        bool AllHumansReady { get; }
        bool IsLocalReady { get; }
        bool IsLocalSlot(int slotIndex);
        bool CanEditOccupant(int slotIndex);
        bool CanEditDetails(int slotIndex);
        bool CanEditTeam(int slotIndex);
    }
}
