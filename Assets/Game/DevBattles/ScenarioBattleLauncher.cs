#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Threading.Tasks;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Ui.Menu.Skirmish;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Starts the scripted battle of a scenario file from the main menu. A player started with
    /// <see cref="ScenarioArguments"/> does it by itself; without them only the Editor's ScenarioRunner calls
    /// <see cref="StartBattle"/>.
    /// </summary>
    public sealed class ScenarioBattleLauncher : IInitializable
    {
        public const int EXIT_DONE = 0;
        public const int EXIT_FAILED = 1;

        private const int WINDOW_WIDTH = 1600;
        private const int WINDOW_HEIGHT = 900;

        // Lives as long as the player: the menu loads again when the battle could not start or was left.
        private static bool _isStarted;

        private readonly SkirmishModel _lobby;
        private readonly IGameFlow _gameFlow;
        private readonly SettingsService _settings;
        private readonly DisplaySettingsApplier _display;
        private readonly FactionCatalog _factions;
        private readonly PlanetCatalog _planets;

        public ScenarioBattleLauncher(SkirmishModel lobby, IGameFlow gameFlow, SettingsService settings,
            DisplaySettingsApplier display, FactionCatalog factions, PlanetCatalog planets)
        {
            _planets = planets;
            _lobby = lobby;
            _gameFlow = gameFlow;
            _settings = settings;
            _display = display;
            _factions = factions;
        }

        public void Initialize()
        {
            if (ScenarioArguments.TryParse(Environment.GetCommandLineArgs(), out ScenarioArguments arguments) &&
                !arguments.IsLoadingTour)
            {
                _ = LaunchAsync(arguments);
            }
        }

        /// <summary>Sets up the skirmish lobby from the file's "battle" block and starts it on its fixed map seed.</summary>
        public string StartBattle(ScenarioFile file)
        {
            ScenarioFile.BattleSetup battle = file.battle;
            SetUpLobby(battle);
            _gameFlow.StartBattle(SkirmishPreset.Create(_lobby.CreatePlayers(), _lobby.Planet, _lobby.MapSize,
                _lobby.VictoryCondition, _lobby.StartingMoney, _lobby.SuperWeapons, _lobby.Ruleset, battle.seed,
                MapSpec.NO_DOCK_LIMIT).Build());
            return $"started {battle.mapSize} {battle.planet} seed={battle.seed}";
        }

        /// <summary>Applies the players, map size and planet of a "battle" block to the skirmish lobby.</summary>
        public void SetUpLobby(ScenarioFile.BattleSetup battle)
        {
            for (int slot = 0; slot < _lobby.Slots.Count; slot++)
            {
                SetUpSlot(slot, battle);
            }

            _lobby.SelectMapSize(ScenarioFile.ParseEnum<MapSize>(battle.mapSize));
            _lobby.SelectPlanet(_planets.GetByKey(battle.planet).PlanetType);
            if (!_lobby.CanStart)
            {
                throw new InvalidOperationException("Skirmish lobby cannot start with this setup.");
            }
        }

        /// <summary>The window of every scripted run; the caller has awaited the saved settings, which it overrides.</summary>
        internal static async Task ApplyWindowAsync(DisplaySettingsApplier display)
        {
            var window = new DisplaySettingsData { WindowMode = DisplayWindowMode.Windowed };
            window.SetResolution(WINDOW_WIDTH, WINDOW_HEIGHT);
            await display.ApplyDisplayAsync(window);
        }

        private async Task LaunchAsync(ScenarioArguments arguments)
        {
            try
            {
                if (_isStarted)
                {
                    throw new InvalidOperationException("The scripted battle returned to the main menu.");
                }

                _isStarted = true;
                // The saved settings finish applying first; the two overrides below hold for this run and are not saved.
                await Awaitable.NextFrameAsync();
                await _settings.Initialization;
                DiagnosticsSwitches.Apply(writeBattleLogFiles: true, DiagnosticsSwitches.DetailedConsoleLogs);
                await ApplyWindowAsync(_display);
                Debug.Log(StartBattle(ScenarioFile.Read(arguments.ScenarioPath)));
            }
            catch (Exception exception)
            {
                // Nobody awaits the launch: the log and the exit code report the failure to run_player.sh.
                Debug.LogException(exception);
                Application.Quit(EXIT_FAILED);
            }
        }

        private void SetUpSlot(int slot, ScenarioFile.BattleSetup battle)
        {
            if (slot >= battle.players.Length)
            {
                _lobby.SelectSlotOccupant(slot, SkirmishSlotOccupant.Closed);
                return;
            }

            ScenarioFile.PlayerSetup player = battle.players[slot];
            SkirmishSlotOccupant occupant = ScenarioFile.ParseEnum<SkirmishSlotOccupant>(player.occupant);
            _lobby.SelectSlotOccupant(slot, occupant);
            if (occupant == SkirmishSlotOccupant.Spectator)
            {
                return;
            }

            _lobby.SelectSlotFaction(slot, _factions.GetByKey(player.faction).FactionType);
            _lobby.SelectSlotTeam(slot, player.team);
        }
    }
}
#endif
