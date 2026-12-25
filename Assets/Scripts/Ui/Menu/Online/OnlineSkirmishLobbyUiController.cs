using EmpireAtWar.Platform.Input;
using System;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Networking.Online.Messages;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Popups;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Menu.Skirmish;
using UnityEngine;

namespace EmpireAtWar.Ui.Menu.Online
{
    /// <summary>
    /// Online Skirmish setup screen. The service seats members before publishing snapshots to both host and
    /// clients. Host setup edits and members' own row edits are published through the service.
    /// </summary>
    public sealed class OnlineSkirmishLobbyUiController : UiController, ISkirmishPresenter, IOnlineSkirmishLobbyScreen,
        ISkirmishAvatarSource, IInitializable, ILateDisposable
    {
        private readonly OnlineMatchService _online;
        private readonly TeamColorPalette _palette;
        private readonly IMenuFactionSfxService _factionAudio;
        private readonly TooltipRequests _tooltips;
        private readonly ISteamPopupService _steamPopups;
        private readonly IConfirmPopupService _confirmPopups;
        private readonly ISettingsService _settings;
        private readonly IAssetService _assets;
        private readonly FactionCatalog _factions;
        private readonly BattleSession _session;
        private readonly IBattlePrewarm _prewarm;
        private readonly SkirmishPlanetPicker _planetPicker;
        private TooltipHoverSubscription _tooltipHover;
        // The lobby keeps its own setup so the offline Skirmish screen is untouched.
        private readonly SkirmishModel _model;
        private SkirmishUi _ui;
        private PopupHandle _invitePicker;
        private PopupHandle _leavePopup;
        private bool _isOpen;
        private bool _applyingSetup;
        private string _appliedSetup = string.Empty;

        public OnlineSkirmishLobbyUiController(IUiService uiService, IUiCancelRouter cancelRouter,
            OnlineMatchService online, TeamColorPalette palette, IMenuFactionSfxService factionAudio,
            ITooltipService tooltipService, ISteamPopupService steamPopups, IPopupService popups,
            IConfirmPopupService confirmPopups, ISettingsService settings, IStartingMoneyData startingMoney,
            IAssetService assets, FactionCatalog factions, IBattlePrewarm prewarm, BattleSession session,
            GameDefaultsData defaults)
            : base(uiService, cancelRouter)
        {
            _session = session;
            _prewarm = prewarm;
            _model = new SkirmishModel(startingMoney, defaults);
            _settings = settings;
            _assets = assets;
            _factions = factions;
            _confirmPopups = confirmPopups;
            _tooltips = new TooltipRequests(tooltipService);
            _online = online;
            _palette = palette;
            _factionAudio = factionAudio;
            _steamPopups = steamPopups;
            _planetPicker = new SkirmishPlanetPicker(uiService, popups);
        }

        private bool IsHost => _online.Role == OnlineRole.Host;

        public void Initialize()
        {
            _online.Changed += Sync;
            _online.SlotEditRequested += ApplyMemberEdit;
            _model.Changed += OnModelChanged;
        }

        public void LateDispose()
        {
            _planetPicker.Close();
            _online.Changed -= Sync;
            _online.SlotEditRequested -= ApplyMemberEdit;
            _model.Changed -= OnModelChanged;
            if (_tooltipHover != null) _tooltipHover.Dispose();
            _tooltipHover = null;
            CloseInvitePicker();
            if (_ui != null)
            {
                _ui.InviteRequested -= InviteFriends;
                _ui.PlanetSelectionRequested -= OpenPlanetPicker;
                _ui.LobbyModeSwitch.ModeSelected -= SwitchMode;
                _ui.Dispose();
            }

            _ui = null;
            Unfocus();
        }

        public void Show()
        {
            if (_ui == null)
            {
                _ui = CreateUi<SkirmishUi>();
                _ui.SetModel(_model);
                _ui.AssignPresenter(this);
                _ui.SetData(_palette, _factions);
                _ui.SetAvatarSource(this);
                _ui.Initialize();
                _ui.SetSuperWeaponsAvailable(_session.HasSuperWeapons);
                _ui.InviteRequested += InviteFriends;
                _ui.PlanetSelectionRequested += OpenPlanetPicker;
                _ui.LobbyModeSwitch.ModeSelected += SwitchMode;
                // Opened from here with a synchronous load, which waits for every load in progress. Loaded now, they
                // cannot stall on the battle assets that load in the background while the lobby is open.
                _assets.LoadComponent<PlanetSelectionPopupUi>(nameof(PlanetSelectionPopupUi));
                _assets.LoadComponent<SteamInvitePopupUi>(nameof(SteamInvitePopupUi));
                _assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog));
                _tooltipHover = new TooltipHoverSubscription(_ui.TooltipHover, HandleTooltipHover, _tooltips);
            }

            _appliedSetup = string.Empty;
            if (IsHost)
            {
                _model.BeginHostLobby(OnlineLobby.HOST_CONNECTION_ID, _online.Steam.PersonaName);
                RestoreHostOccupants();
            }
            else _model.BeginClientLobby();
            _isOpen = true;
            Sync();
            // A launch-argument join creates this screen before PlayUi: draw above screens created later.
            _ui.transform.SetAsLastSibling();
            _ui.Show();
            Focus();
        }

        public void Hide()
        {
            _planetPicker.Close();
            _isOpen = false;
            _prewarm.Cancel();
            if (_leavePopup != null) _confirmPopups.Close(_leavePopup);
            _tooltips.HideAll();
            CloseInvitePicker();
            _ui.Hide();
            Unfocus();
        }

        // X and Escape ask first; confirming leaves the lobby and the online route then closes this screen.
        public void Close()
        {
            if (_leavePopup != null) return;
            _leavePopup = _confirmPopups.ShowAccept(
                new AcceptPopupContent("Leave lobby?", "Leave the lobby and return to the Online screen?", "Leave", "Stay"),
                result =>
                {
                    _leavePopup = null;
                    if (result == ConfirmPopupResult.Accepted) Leave();
                });
        }

        private void Leave()
        {
            _planetPicker.Close();
            CloseInvitePicker();
            _online.LeaveLobby();
        }

        protected override bool HandleCancel()
        {
            if (_ui.CloseColorPalette()) return true;

            Close();
            return true;
        }

        public void StartGame()
        {
            if (!IsHost)
            {
                _online.SetReady(!_model.IsLocalReady);
                return;
            }

            if (_model.CanStart)
            {
                _planetPicker.Close();
                CloseInvitePicker();
                // Only the host draws; clients receive the result inside the battle setup.
                _online.StartSkirmish(_model.CreateBattle(), _model.CreateMemberSlots());
            }
        }

        /// <summary>Host only (clients cannot open the dropdown). A member's row offers Kick, which frees the seat.</summary>
        public void SelectSlotOccupant(int slotIndex, int occupantIndex)
        {
            SkirmishSlotSetup slot = _model.Slots[slotIndex];
            if (slot.IsHuman) _online.Kick(slot.MemberId);
            else
            {
                _model.SelectSlotOccupant(slotIndex, (SkirmishSlotOccupant)occupantIndex);
                _settings.SetLobbyOccupant(slotIndex, occupantIndex, online: true);
            }
        }

        // The host's last choice for each non-human row, e.g. the AI difficulty, comes back with the lobby.
        private void RestoreHostOccupants()
        {
            for (int i = 1; i < _model.Slots.Count; i++)
            {
                int saved = _settings.Saved.Lobby.GetOccupantChoice(i, online: true);
                if (saved >= 0 && saved != (int)SkirmishSlotOccupant.Human && !_model.Slots[i].IsHuman)
                    _model.SelectSlotOccupant(i, (SkirmishSlotOccupant)saved);
            }
        }

        public void SelectSlotFaction(int slotIndex, int factionIndex)
        {
            SkirmishSlotSetup slot = _model.Slots[slotIndex];
            FactionType faction = _factions.At(factionIndex).FactionType;
            if (_model.IsLocalSlot(slotIndex) && slot.Faction != faction)
            {
                _factionAudio.PlaySelection(faction);
            }

            if (IsHost)
            {
                _model.SelectSlotFaction(slotIndex, faction);
            }
            else
            {
                _online.SendSlotEdit((int)faction, slot.Team, slot.ColorIndex);
            }
        }

        public void SelectSlotTeam(int slotIndex, int teamIndex)
        {
            SkirmishSlotSetup slot = _model.Slots[slotIndex];
            if (IsHost) _model.SelectSlotTeam(slotIndex, teamIndex);
            else _online.SendSlotEdit((int)slot.Faction, teamIndex, slot.ColorIndex);
        }

        public void SelectSlotColor(int slotIndex, int colorIndex)
        {
            SkirmishSlotSetup slot = _model.Slots[slotIndex];
            if (IsHost) _model.SelectSlotColor(slotIndex, colorIndex);
            else _online.SendSlotEdit((int)slot.Faction, slot.Team, colorIndex);
        }

        public void SelectPlanet(int index) => _model.SelectPlanet((PlanetType)index);

        public void SelectMapSize(int index) => _model.SelectMapSize((MapSize)index);

        public void SelectVictoryCondition(int index) => _model.SelectVictoryCondition((BattleVictoryCondition)index);

        public void SelectRuleset(BattleRuleset ruleset) => _model.SelectRuleset(ruleset);

        public void SelectStartingMoney(float amount) => _model.SelectStartingMoney(amount);

        public void SelectSuperWeapons(bool enabled) => _model.SelectSuperWeapons(enabled);

        private void Sync()
        {
            if (!_isOpen) return;
            if (!_online.IsInLobby || _online.IsInBattle || _online.Mode != LobbyMode.Skirmish)
            {
                _planetPicker.Close();
                CloseInvitePicker();
                _ui.SetInviteAvailable(false);
                return;
            }
            if (_online.SetupJson.Length > 0 && _online.SetupJson != _appliedSetup)
            {
                _applyingSetup = true;
                try
                {
                    _model.ApplyLobby(JsonUtility.FromJson<SkirmishLobbySnapshot>(_online.SetupJson),
                        IsHost ? OnlineLobby.HOST_CONNECTION_ID : _online.LocalConnectionId);
                    _appliedSetup = _online.SetupJson;
                }
                finally
                {
                    _applyingSetup = false;
                }
            }

            bool canInvite = _online.IsSteamLobby;
            if (!_model.CanEditSettings) _planetPicker.Close();
            if (!canInvite) CloseInvitePicker();
            _ui.SetInviteAvailable(canInvite);
            if (IsHost) _ui.LobbyModeSwitch.Render(_online.Mode, _online.CanSwitchLobbyMode(LobbyMode.Survival));
            else _ui.LobbyModeSwitch.Hide();
            _ui.ShowLobbyStatus(CreateStatus());
            // Host and clients load the battle's assets while the lobby is open; the start then finds them loaded.
            if (_model.CanStart) _prewarm.Request(_model.CreateBattle());
        }

        private void OnModelChanged()
        {
            if (!_isOpen) return;
            if (IsHost && !_applyingSetup)
            {
                _appliedSetup = JsonUtility.ToJson(_model.CaptureLobby());
                _online.PublishSetup(_appliedSetup);
            }
            _ui.Render();
        }

        private void ApplyMemberEdit(int connectionId, LobbySlotEditMessage edit)
        {
            FactionType faction = (FactionType)edit.Faction;
            // The value comes from another PC: an edit with an unknown faction is ignored.
            if (_factions.Contains(faction))
            {
                _model.TryEditMemberSlot(connectionId, faction, edit.Team, edit.Color);
            }
        }

        // The online route swaps this screen for the new mode's screen.
        private void SwitchMode(LobbyMode mode) => _online.SwitchLobbyMode(mode);

        private void InviteFriends() => _invitePicker = _steamPopups.OpenInvitePicker();

        private void OpenPlanetPicker()
        {
            _tooltips.HideAll();
            _planetPicker.Open(_model, this, _ui);
        }

        private void CloseInvitePicker()
        {
            _steamPopups.CloseInvitePicker(_invitePicker);
            _invitePicker = null;
        }

        public bool TryGetAvatar(ulong steamId, out Texture2D avatar) => _online.Steam.TryGetAvatar(steamId, out avatar);

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source) =>
            _tooltips.Show(source, key, anchor, () => _isOpen, () => new TooltipContent(
                title: (string)key == "Start battle" && !IsHost ? "Ready" : (string)key,
                description: (string)key switch
                {
                    "Start battle" when IsHost && !_model.CanStart => _model.ActiveTeamCount < 2
                        ? "Choose at least two opposing teams to start a battle."
                        : "Choose a larger map or close player slots to fit this map.",
                    "Start battle" => IsHost
                        ? _model.AllHumansReady ? "Start the battle for every player."
                            : "Start now, even though not every player is ready."
                        : _model.IsLocalReady ? "Tell the host you are not ready yet." : "Tell the host you are ready.",
                    "Close" => "Leave the lobby.",
                    "Planet" => $"The battlefield, picked by the host. Current: {_ui.PlanetName}.",
                    "Map size" => $"The generated battlefield size, picked by the host. Current: {_model.MapSize}.",
                    "Victory condition" => $"The battle objective, picked by the host. Current: {_model.VictoryCondition}.",
                    "Rules" => $"The battle rules, picked by the host. Current: {_model.Ruleset}. " + SkirmishScreenText.DescribeRules(
                        _assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(_model.Ruleset)),
                    "Starting credits" => $"Credits per player at battle start: {_model.StartingMoney:0}.",
                    "Player" => IsHost
                        ? "Players pick their own faction, team and colour. You set AI rows, open seats and can kick a player."
                        : "Pick your own faction, team and colour. The host sets the other rows.",
                    _ => throw new ArgumentOutOfRangeException(nameof(key))
                }));

        private string CreateStatus()
        {
            if (_online.LastError != OnlineError.None) return OnlineErrorText.Describe(_online.LastError);
            if (!IsHost)
                return "Pick your faction, team and colour, then press READY. The host starts the battle."
                    + (_online.IsSteamLobby ? " Invite friends from Steam." : string.Empty);
            string addresses = string.Join(", ", _online.LocalAddresses().Select(address => $"{address}:{_online.Port}"));
            return _online.IsSteamLobby
                ? $"Friends join from a Steam invite or by IP {addresses}."
                : $"LAN / IP game: players on your network join by IP {addresses}.";
        }
    }
}
