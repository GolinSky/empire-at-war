using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Ui.Menu.Skirmish;

namespace EmpireAtWar.Ui.Menu.Tutorial
{
    /// <summary>
    /// The guided tutorial battle shown on the Skirmish setup screen. The player picks only their faction and colour;
    /// the opponent takes the rival faction and every other setting is fixed by <see cref="TutorialPreset"/>.
    /// </summary>
    public sealed class TutorialSetupModel : Model, ISkirmishModelObserver
    {
        public const int PLAYER_SLOT = 0;
        private const int OPPONENT_SLOT = 1;

        private readonly GameDefaultsData _defaults;
        private readonly SkirmishSlotSetup[] _slots;

        public event Action Changed;

        /// <param name="defaultOpponent">The tutorial opponent of <see cref="GameDefaultsData.TutorialPlayerFaction"/>.</param>
        public TutorialSetupModel(GameDefaultsData defaults, FactionType defaultOpponent)
        {
            _defaults = defaults;
            FactionType player = defaults.TutorialPlayerFaction;
            _slots = new[]
            {
                new SkirmishSlotSetup(SkirmishSlotOccupant.Human, player, 0, 0),
                new SkirmishSlotSetup(SkirmishOccupantDifficulty.ToOccupant(defaults.TutorialOpponentDifficulty),
                    defaultOpponent, 1, 1),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, player, 0, 2),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, defaultOpponent, 1, 3),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, player, 0, 4),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, defaultOpponent, 1, 5),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, player, 0, 6),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, defaultOpponent, 1, 7)
            };
        }

        public IReadOnlyList<SkirmishSlotSetup> Slots => _slots;
        public int TeamCount => LineupRules.MAX_PLAYERS;
        public int ActivePlayerCount => _slots.Count(slot => slot.IsOpen);
        public int ActiveTeamCount => _slots.Where(slot => slot.IsOpen).Select(slot => slot.Team).Distinct().Count();
        public PlanetType Planet => _defaults.TutorialPlanet;
        public MapSize MapSize => _defaults.TutorialMapSize;
        public BattleVictoryCondition VictoryCondition => _defaults.TutorialVictoryCondition;
        public float MinStartingMoney => _defaults.TutorialStartingMoney;
        public float MaxStartingMoney => _defaults.TutorialStartingMoney;
        public float StartingMoney => _defaults.TutorialStartingMoney;
        public bool CanStart => true;
        // The tutorial player has every battle feature.
        public bool SuperWeapons => true;
        public BattleRuleset Ruleset => BattleRuleset.Standard;

        public bool IsOnline => false;
        public bool IsHost => false;
        public int LocalMemberId => SkirmishModel.NO_MEMBER;
        public bool CanEditSettings => false;
        public int HumanCount => _slots.Count(slot => slot.IsHuman);
        public int ReadyHumanCount => HumanCount;
        public bool AllHumansReady => true;
        public bool IsLocalReady => false;

        public bool IsLocalSlot(int slotIndex) => slotIndex == PLAYER_SLOT;
        public bool CanEditOccupant(int slotIndex) => false;
        public bool CanEditDetails(int slotIndex) => slotIndex == PLAYER_SLOT;
        public bool CanEditTeam(int slotIndex) => false;

        public FactionType PlayerFaction => _slots[PLAYER_SLOT].Faction;

        public void SelectPlayerFaction(FactionType faction, FactionType opponentFaction)
        {
            _slots[PLAYER_SLOT].Faction = faction;
            _slots[OPPONENT_SLOT].Faction = opponentFaction;
            Changed?.Invoke();
        }

        public void SelectPlayerColor(int colorIndex)
        {
            SkirmishSlotColors.Select(_slots, PLAYER_SLOT, colorIndex);
            Changed?.Invoke();
        }

        public BattleDefinition CreateBattle() => TutorialPreset.Create(PlayerFaction, _slots[OPPONENT_SLOT].Faction,
            _slots[PLAYER_SLOT].ColorIndex, _slots[OPPONENT_SLOT].ColorIndex, _defaults);

    }
}
