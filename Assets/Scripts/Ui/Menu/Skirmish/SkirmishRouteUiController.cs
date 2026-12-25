using EmpireAtWar.Platform.Input;
using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Base.Popups;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    public class SkirmishRouteUiController : UiController, ISkirmishRoute, ISkirmishPresenter, ILateDisposable
    {
        private readonly IGameFlow _gameCommand;
        private readonly IMenuFactionSfxService _factionAudio;
        private SkirmishUi _ui;
        private readonly SkirmishPlanetPicker _planetPicker;

        private readonly TeamColorPalette _teamColorPalette;
        private readonly SkirmishModel _model;
        private readonly ISettingsService _settings;
        private readonly IAssetService _assets;
        private readonly FactionCatalog _factions;
        private readonly BattleSession _session;
        private readonly TooltipRequests _tooltips;
        private TooltipHoverSubscription _tooltipHover;

        private readonly IBattlePrewarm _prewarm;

        private bool _isOpen;

        public SkirmishRouteUiController(
            IUiService uiService,
            IUiCancelRouter cancelRouter,
            IGameFlow gameCommand,
            ITooltipService tooltipService,
            SkirmishModel model, TeamColorPalette teamColorPalette,
            IMenuFactionSfxService factionAudio, IPopupService popups, ISettingsService settings,
            IAssetService assets, FactionCatalog factions, IBattlePrewarm prewarm, BattleSession session) : base(uiService, cancelRouter)
        {
            _session = session;
            _prewarm = prewarm;
            _settings = settings;
            _assets = assets;
            _factions = factions;
            _planetPicker = new SkirmishPlanetPicker(uiService, popups);
            _teamColorPalette = teamColorPalette;
            _factionAudio = factionAudio;
            _gameCommand = gameCommand;
            _model = model;
            _tooltips = new TooltipRequests(tooltipService);
        }

        public void LateDispose()
        {
            _planetPicker.Close();
            _model.Changed -= Render;
            _model.Changed -= RequestPrewarm;
            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (_ui != null)
            {
                _ui.PlanetSelectionRequested -= OpenPlanetPicker;
                _ui.Dispose();
            }
            _tooltipHover = null;
            _ui = null;
            Unfocus();
        }

        public void Open()
        {
            if (_ui == null)
            {
                RestoreAiOccupants();
                _ui = CreateUi<SkirmishUi>();
                _ui.SetModel(_model);
                _ui.AssignPresenter(this);
                _ui.SetData(_teamColorPalette, _factions);
                _ui.Initialize();
                _ui.SetSuperWeaponsAvailable(_session.HasSuperWeapons);
                _ui.PlanetSelectionRequested += OpenPlanetPicker;
                _model.Changed += Render;
                _model.Changed += RequestPrewarm;
                // The planet picker is the one screen that opens from here with a synchronous load, and a
                // synchronous load waits for every load in progress. Loaded now, it cannot stall on the battle
                // assets that load in the background while this screen is open.
                _assets.LoadComponent<PlanetSelectionPopupUi>(nameof(PlanetSelectionPopupUi));
                _assets.LoadComponent<PopupBlockerUi>(nameof(PopupBlockerUi));
                _tooltipHover = new TooltipHoverSubscription(_ui.TooltipHover,
                    HandleTooltipHover, _tooltips);
            }

            _ui.Show();
            _isOpen = true;
            Focus();
            RequestPrewarm();
        }

        public void Close()
        {
            _planetPicker.Close();
            _isOpen = false;
            _prewarm.Cancel();
            _tooltips.HideAll();
            _ui.Hide();
            Unfocus();
        }

        protected override bool HandleCancel()
        {
            if (_ui.CloseColorPalette()) return true;

            Close();
            return true;
        }

        public void StartGame()
        {
            if (!_model.CanStart) return;
            _planetPicker.Close();
            _gameCommand.StartBattle(_model.CreateBattle());
        }

        private void OpenPlanetPicker()
        {
            _tooltips.HideAll();
            _planetPicker.Open(_model, this, _ui);
        }

        public void SelectSlotOccupant(int slotIndex, int occupantIndex)
        {
            _model.SelectSlotOccupant(slotIndex, (SkirmishSlotOccupant)occupantIndex);
            _settings.SetLobbyOccupant(slotIndex, occupantIndex);
        }

        private void RestoreAiOccupants()
        {
            for (int i = 1; i < _model.Slots.Count; i++)
            {
                var saved = (SkirmishSlotOccupant)_settings.Saved.Lobby.GetOccupantChoice(i);
                if (saved >= SkirmishSlotOccupant.Closed && saved <= SkirmishSlotOccupant.AiUltraHard)
                    _model.SelectSlotOccupant(i,
                        saved == SkirmishSlotOccupant.AiUltraHard ? SkirmishSlotOccupant.AiMedium : saved);
            }
        }

        public void SelectSlotFaction(int slotIndex, int factionIndex)
        {
            SkirmishSlotSetup slot = _model.Slots[slotIndex];
            FactionType faction = _factions.At(factionIndex).FactionType;
            bool changed = slot.IsHuman && slot.Faction != faction;
            _model.SelectSlotFaction(slotIndex, faction);
            if (changed) _factionAudio.PlaySelection(slot.Faction);
        }

        public void SelectSlotTeam(int slotIndex, int teamIndex)
        {
            _model.SelectSlotTeam(slotIndex, teamIndex);
        }

        public void SelectSlotColor(int slotIndex, int colorIndex)
        {
            _model.SelectSlotColor(slotIndex, colorIndex);
        }

        public void SelectPlanet(int index)
        {
            _model.SelectPlanet((PlanetType)index);
        }

        public void SelectMapSize(int index)
        {
            _model.SelectMapSize((MapSize)index);
        }

        public void SelectVictoryCondition(int index)
        {
            _model.SelectVictoryCondition((BattleVictoryCondition)index);
        }

        public void SelectRuleset(BattleRuleset ruleset) => _model.SelectRuleset(ruleset);

        public void SelectStartingMoney(float amount)
        {
            _model.SelectStartingMoney(amount);
        }

        public void SelectSuperWeapons(bool enabled) => _model.SelectSuperWeapons(enabled);

        private void Render()
        {
            if (_ui != null) _ui.Render();
        }

        // The battle's assets start loading while the player still chooses; Start then finds them loaded.
        private void RequestPrewarm()
        {
            if (_isOpen && _model.CanStart) _prewarm.Request(_model.CreateBattle());
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source) =>
            _tooltips.Show(source, key, anchor, () => _isOpen, () => new TooltipContent(title: (string)key,
                description: (string)key switch
                {
                    "Start battle" when _model.CanStart => "Start the battle with the current setup.",
                    "Start battle" when _model.ActiveTeamCount < 2 => "Choose at least two opposing teams to start a battle.",
                    "Start battle" => "Choose a larger map or close player slots to fit this map.",
                    "Close" => "Return to mode selection.",
                    "Planet" => $"Choose the battlefield. Current: {_ui.PlanetName}.",
                    "Map size" => $"Choose the generated battlefield size. Current: {_model.MapSize}.",
                    "Victory condition" => $"Choose the battle objective. Current: {_model.VictoryCondition}.",
                    "Rules" => $"Choose the battle rules. Current: {_model.Ruleset}. " + SkirmishScreenText.DescribeRules(
                        _assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(_model.Ruleset)),
                    "Starting credits" => $"Credits per player at battle start: {_model.StartingMoney:0}.",
                    "Player" => "Choose the occupant, AI difficulty, faction, team and colour. Players on the same team are allies.",
                    _ => throw new ArgumentOutOfRangeException(nameof(key))
                }));
    }
}
