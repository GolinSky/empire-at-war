using EmpireAtWar.Platform.Input;
using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Anchors;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Menu.Skirmish;

namespace EmpireAtWar.Ui.Menu.Tutorial
{
    /// <summary>
    /// Tutorial setup on the Skirmish setup screen: the player picks faction and colour; every other control shows the
    /// fixed tutorial battle and stays locked, so its presenter intents can never arrive.
    /// </summary>
    public sealed class TutorialRouteUiController : UiController, ITutorialRoute, ISkirmishPresenter, ILateDisposable
    {
        private readonly IGameFlow _gameCommand;
        private readonly TutorialSetupModel _model;
        private readonly TeamColorPalette _palette;
        private readonly FactionCatalog _factions;
        private readonly BattleSession _session;
        private readonly IMenuFactionSfxService _factionAudio;
        private readonly TutorialSetupHintsUiController _hints;
        private readonly TooltipRequests _tooltips;
        private TooltipHoverSubscription _tooltipHover;
        private readonly IBattlePrewarm _prewarm;
        private SkirmishUi _ui;
        private bool _isOpen;

        public TutorialRouteUiController(IUiService uiService, IUiCancelRouter cancelRouter, IGameFlow gameCommand,
            TutorialSetupModel model, TeamColorPalette palette, IMenuFactionSfxService factionAudio,
            TutorialSetupHintsUiController hints, ITooltipService tooltipService, FactionCatalog factions,
            IBattlePrewarm prewarm, BattleSession session)
            : base(uiService, cancelRouter)
        {
            _session = session;
            _prewarm = prewarm;
            _gameCommand = gameCommand;
            _model = model;
            _palette = palette;
            _factions = factions;
            _factionAudio = factionAudio;
            _hints = hints;
            _tooltips = new TooltipRequests(tooltipService);
        }

        public void Open()
        {
            if (_ui == null)
            {
                _ui = CreateUi<SkirmishUi>();
                _ui.SetModel(_model);
                _ui.AssignPresenter(this);
                _ui.SetData(_palette, _factions);
                _ui.Initialize();
                _ui.SetSuperWeaponsAvailable(_session.HasSuperWeapons);
                _model.Changed += Render;
                _model.Changed += RequestPrewarm;
                _tooltipHover = new TooltipHoverSubscription(_ui.TooltipHover, HandleTooltipHover, _tooltips);
            }

            _ui.Show();
            _isOpen = true;
            Focus();
            _hints.Begin();
            RequestPrewarm();
        }

        public void Close()
        {
            _isOpen = false;
            _prewarm.Cancel();
            _hints.End();
            _tooltips.HideAll();
            _ui.Hide();
            Unfocus();
        }

        public void StartGame()
        {
            _hints.End();
            _gameCommand.StartBattle(_model.CreateBattle());
        }

        public void SelectSlotFaction(int slotIndex, int factionIndex)
        {
            RequirePlayerSlot(slotIndex);
            FactionDefinition definition = _factions.At(factionIndex);
            FactionType faction = definition.FactionType;
            bool changed = faction != _model.PlayerFaction;
            _model.SelectPlayerFaction(faction, definition.TutorialOpponent.FactionType);
            if (changed) _factionAudio.PlaySelection(faction);
            _hints.Complete(TutorialAnchorId.SetupFaction);
        }

        public void SelectSlotColor(int slotIndex, int colorIndex)
        {
            RequirePlayerSlot(slotIndex);
            _model.SelectPlayerColor(colorIndex);
            _hints.Complete(TutorialAnchorId.SetupColor);
        }

        public void SelectSlotOccupant(int slotIndex, int occupantIndex) => throw Locked();
        public void SelectSlotTeam(int slotIndex, int teamIndex) => throw Locked();
        public void SelectPlanet(int index) => throw Locked();
        public void SelectMapSize(int index) => throw Locked();
        public void SelectVictoryCondition(int index) => throw Locked();
        public void SelectRuleset(BattleRuleset ruleset) => throw Locked();
        public void SelectStartingMoney(float amount) => throw Locked();
        public void SelectSuperWeapons(bool enabled) => throw Locked();

        protected override bool HandleCancel()
        {
            Close();
            return true;
        }

        public void LateDispose()
        {
            _model.Changed -= Render;
            _model.Changed -= RequestPrewarm;
            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (_ui != null) _ui.Dispose();
            _tooltipHover = null;
            _ui = null;
            Unfocus();
        }

        private void Render() => _ui.Render();

        // The battle's assets start loading while the player still chooses; Start then finds them loaded.
        private void RequestPrewarm()
        {
            if (_isOpen) _prewarm.Request(_model.CreateBattle());
        }

        private static void RequirePlayerSlot(int slotIndex)
        {
            if (slotIndex != TutorialSetupModel.PLAYER_SLOT)
                throw new ArgumentOutOfRangeException(nameof(slotIndex), slotIndex, "Only the player's row is editable.");
        }

        private static InvalidOperationException Locked() =>
            new InvalidOperationException("The tutorial battle setup is fixed.");

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source) =>
            _tooltips.Show(source, key, anchor, () => _isOpen, () => new TooltipContent(title: (string)key,
                description: (string)key switch
                {
                    "Start battle" => "Start the tutorial battle.",
                    "Close" => "Return to mode selection.",
                    "Planet" => $"Fixed for the tutorial: {_ui.PlanetName}.",
                    "Map size" => $"Fixed for the tutorial: {_model.MapSize}.",
                    "Victory condition" => "Fixed for the tutorial: destroy the opponent's base.",
                    "Rules" => $"Fixed for the tutorial: {_model.Ruleset}.",
                    "Starting credits" => $"Fixed for the tutorial: {_model.StartingMoney:0} credits.",
                    "Player" => "Choose your faction and colour. The tutorial sets your opponent and the teams.",
                    _ => throw new ArgumentOutOfRangeException(nameof(key))
                }));
    }
}
