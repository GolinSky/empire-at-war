using EmpireAtWar.Platform.Input;
using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Ui.Menu.Survival
{
    public sealed class SurvivalRouteUiController : UiController, ISurvivalRoute, ISurvivalPresenter, ILateDisposable
    {
        private readonly SurvivalModel _model;
        private readonly IGameFlow _gameCommand;
        private readonly IMenuFactionSfxService _factionAudio;
        private readonly FactionCatalog _factions;
        private readonly BattleSession _session;
        private readonly TooltipRequests _tooltips;
        private TooltipHoverSubscription _tooltipHover;
        private readonly IBattlePrewarm _prewarm;
        private SurvivalUi _ui;
        private bool _isOpen;
        public SurvivalRouteUiController(IUiService uiService, IUiCancelRouter cancelRouter, SurvivalModel model,
            IGameFlow gameCommand, IMenuFactionSfxService factionAudio, ITooltipService tooltipService,
            FactionCatalog factions, IBattlePrewarm prewarm, BattleSession session) : base(uiService, cancelRouter)
        {
            _session = session;
            _prewarm = prewarm;
            _model = model;
            _gameCommand = gameCommand;
            _factionAudio = factionAudio;
            _factions = factions;
            _tooltips = new TooltipRequests(tooltipService);
        }

        public void StartBattle() => _gameCommand.StartBattle(_model.CreateBattle());

        public void Open()
        {
            if (_ui == null)
            {
                _ui = CreateUi<SurvivalUi>();
                _ui.SetModel(_model);
                _ui.AssignPresenter(this);
                _ui.SetFactions(_factions);
                _ui.Initialize();
                _ui.SetSuperWeaponsAvailable(_session.HasSuperWeapons);
                _tooltipHover = new TooltipHoverSubscription(_ui.TooltipHover, HandleTooltipHover, _tooltips);
                _model.Changed += Render;
                _model.Changed += RequestPrewarm;
            }
            _ui.Show();
            Focus();
            _isOpen = true;
            RequestPrewarm();
        }

        public void Close()
        {
            _isOpen = false;
            _prewarm.Cancel();
            _tooltips.HideAll();
            _ui.Hide();
            Unfocus();
        }
        protected override bool HandleCancel() { Close(); return true; }
        public void SelectPlayer(int index)
        {
            FactionType faction = _factions.At(index).FactionType;
            bool changed = _model.PlayerFaction != faction;
            _model.SelectPlayer(faction);
            if (changed) _factionAudio.PlaySelection(faction);
        }
        public void SelectAlly(int index) => _model.SelectAlly(index == 0 ? null : _factions.At(index - 1).FactionType);
        public void SelectEnemy(int index) => _model.SelectEnemy(_factions.At(index).FactionType);
        public void SelectMapSize(MapSize size) => _model.SelectMapSize(size);
        public void SelectDifficulty(int index) => _model.SelectDifficulty((EnemyAiDifficulty)index);
        public void SelectSuperWeapons(bool enabled) => _model.SelectSuperWeapons(enabled);
        private void Render() => _ui.Render();

        // The battle's assets start loading while the player still chooses; Start then finds them loaded.
        private void RequestPrewarm()
        {
            if (_isOpen) _prewarm.Request(_model.CreateBattle());
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source) =>
            _tooltips.Show(source, key, anchor, () => _ui.IsVisible, () => new TooltipContent(
                title: (string)key, description: (string)key switch
                {
                    "Start battle" => "Start Survival with the current setup.",
                    "Close" => "Return to the previous menu.",
                    "Player faction" => "Choose the faction you command.",
                    "Ally faction" => "Add an AI ally to help defend against the waves.",
                    "Enemy faction" => "Choose the faction that sends the enemy waves.",
                    "Map size" => $"Choose the battlefield size. Current size is {_model.MapSize}.",
                    "Difficulty" => "Choose how challenging the enemy waves are.",
                    _ => throw new ArgumentOutOfRangeException(nameof(key))
                }));

        public void LateDispose()
        {
            _model.Changed -= Render;
            _model.Changed -= RequestPrewarm;
            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (_ui != null) _ui.Dispose();
            _ui = null;
            Unfocus();
        }
    }
}
