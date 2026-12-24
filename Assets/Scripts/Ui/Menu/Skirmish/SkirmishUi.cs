using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Popups;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Menu.Online;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    public class SkirmishUi : BaseUi
    {
        private ISkirmishModelObserver _model;
        private ISkirmishPresenter _presenter;

        [SerializeField] private Button closeButton;
        [SerializeField] private Button startGameButton;
        [SerializeField] private TMP_Text startGameLabel;
        [SerializeField] private Button inviteButton;
        [SerializeField] private LobbyModeSwitchView lobbyModeSwitch;
        [SerializeField] private SkirmishSlotRowView[] slotRows;
        [SerializeField] private SkirmishColorPaletteView colorPalette;
        [SerializeField] private Button planetButton;
        [SerializeField] private TMP_Text planetLabel;
        [SerializeField] private Button planetPreviewButton;
        [SerializeField] private RawImage planetPreviewImage;
        [SerializeField] private RawImage generationPatternImage;
        [SerializeField] private TMP_Text patternNameText;
        [SerializeField] private MapGenerationSettings mapSettings;
        [SerializeField] private Texture2D coruscantPreview;
        [SerializeField] private Texture2D kaminoPreview;
        [SerializeField] private DictionaryWrapper<PlanetType, Texture2D> planetPreviews;
        [SerializeField] private TMP_Dropdown mapSizeDropdown;
        [SerializeField] private TMP_Dropdown victoryConditionDropdown;
        [SerializeField] private TMP_Dropdown rulesetDropdown;
        [SerializeField] private Slider startingMoneySlider;
        [SerializeField] private Toggle superWeaponsToggle;
        [SerializeField] private TMP_Text startingMoneyText;
        [SerializeField] private TMP_Text activeSlotsText;
        [SerializeField] private TMP_Text readinessText;
        [SerializeField] private TMP_Text matchSummaryText;
        [SerializeField] private Graphic readinessIndicator;
        [SerializeField] private CanvasGroup startGameContent;
        [SerializeField] private TooltipHoverView tooltipHover;
        private TeamColorPalette _palette;
        private FactionCatalog _factions;
        private string _offlineStartLabel;
        private string _lobbyStatus = string.Empty;
        private ISkirmishAvatarSource _avatars;

        private bool _isInitialized;
        private Button _planetOpener;
        private int _colorSlot = -1;
        private int _colorMember;
        private SkirmishSlotOccupant _colorOccupant;

        public event Action PlanetSelectionRequested;

        /// <summary>Online lobby route only.</summary>
        public event Action InviteRequested;


        public TooltipHoverView TooltipHover => tooltipHover;
        /// <summary>Online lobby route only.</summary>
        public LobbyModeSwitchView LobbyModeSwitch => lobbyModeSwitch;

        public void Initialize()
        {
            if (_isInitialized)
            {
                return;
            }

            if (_model == null || _presenter == null || _palette == null || _factions == null)
            {
                throw new InvalidOperationException("Skirmish UI dependencies must be set before initialization.");
            }

            string[] factionOptions = _factions.GetDisplayNames();
            string[] teamOptions = CreateTeamOptions(_model.TeamCount);
            colorPalette.Initialize(_palette);
            colorPalette.ColorSelected += SelectColor;
            for (int i = 0; i < slotRows.Length; i++)
            {
                SkirmishSlotRowView row = slotRows[i];
                row.Initialize(i, factionOptions, teamOptions);
                row.OccupantChanged += HandleOccupantChanged;
                row.FactionChanged += _presenter.SelectSlotFaction;
                row.TeamChanged += _presenter.SelectSlotTeam;
                row.ColorRequested += OpenColorPalette;
            }

            SetData<MapSize>(mapSizeDropdown);
            SetData<BattleVictoryCondition>(victoryConditionDropdown);
            victoryConditionDropdown.options[(int)BattleVictoryCondition.DestroyEnemyFleet].text = "Destroy enemy fleet";
            victoryConditionDropdown.options[(int)BattleVictoryCondition.DestroyOpponentBase].text = "Destroy opponent base";
            victoryConditionDropdown.RefreshShownValue();
            SetData<BattleRuleset>(rulesetDropdown);
            SetStartingMoneySliderData();
            _offlineStartLabel = startGameLabel.text;
            SetInviteAvailable(false);
            lobbyModeSwitch.Initialize();
            Render();
            closeButton.onClick.AddListener(_presenter.Close);
            startGameButton.onClick.AddListener(_presenter.StartGame);
            inviteButton.onClick.AddListener(RaiseInviteRequested);
            planetButton.onClick.AddListener(OpenPlanetSelection);
            planetPreviewButton.onClick.AddListener(OpenPlanetPreviewSelection);
            mapSizeDropdown.onValueChanged.AddListener(_presenter.SelectMapSize);
            victoryConditionDropdown.onValueChanged.AddListener(_presenter.SelectVictoryCondition);
            rulesetDropdown.onValueChanged.AddListener(OnRulesetChanged);
            startingMoneySlider.onValueChanged.AddListener(OnStartingMoneySliderChanged);
            superWeaponsToggle.onValueChanged.AddListener(_presenter.SelectSuperWeapons);
            _isInitialized = true;
        }

        public void Dispose()
        {
            if (!_isInitialized)
            {
                return;
            }
            CloseColorPalette();
            colorPalette.ColorSelected -= SelectColor;
            colorPalette.Dispose();
            foreach (SkirmishSlotRowView row in slotRows)
            {
                row.OccupantChanged -= HandleOccupantChanged;
                row.FactionChanged -= _presenter.SelectSlotFaction;
                row.TeamChanged -= _presenter.SelectSlotTeam;
                row.ColorRequested -= OpenColorPalette;
                row.Dispose();
            }

            closeButton.onClick.RemoveListener(_presenter.Close);
            startGameButton.onClick.RemoveListener(_presenter.StartGame);
            inviteButton.onClick.RemoveListener(RaiseInviteRequested);
            lobbyModeSwitch.Dispose();
            planetButton.onClick.RemoveListener(OpenPlanetSelection);
            planetPreviewButton.onClick.RemoveListener(OpenPlanetPreviewSelection);
            mapSizeDropdown.onValueChanged.RemoveListener(_presenter.SelectMapSize);
            victoryConditionDropdown.onValueChanged.RemoveListener(_presenter.SelectVictoryCondition);
            rulesetDropdown.onValueChanged.RemoveListener(OnRulesetChanged);
            startingMoneySlider.onValueChanged.RemoveListener(OnStartingMoneySliderChanged);
            superWeaponsToggle.onValueChanged.RemoveListener(_presenter.SelectSuperWeapons);
            _isInitialized = false;
        }

        public void SetModel(ISkirmishModelObserver model)
        {
            _model = model;
        }

        public void AssignPresenter(ISkirmishPresenter presenter)
        {
            if (_presenter != null)
            {
                throw new System.InvalidOperationException("Presenter is already assigned.");
            }
            _presenter = presenter;
        }

        public void SetData(TeamColorPalette palette, FactionCatalog factions)
        {
            _palette = palette;
            _factions = factions;
        }

        /// <summary>Online lobby: Steam avatars for the members' rows.</summary>
        public void SetAvatarSource(ISkirmishAvatarSource avatars) => _avatars = avatars;

        /// <summary>Online lobby: the Steam invite button replaces the active slot count.</summary>
        public void SetInviteAvailable(bool available)
        {
            inviteButton.gameObject.SetActive(available);
            activeSlotsText.gameObject.SetActive(!available);
        }

        /// <summary>Online lobby: how friends reach this lobby, or the last error; replaces the match summary.</summary>
        public void ShowLobbyStatus(string status)
        {
            _lobbyStatus = status;
            if (_isInitialized) Render();
        }

        private static string[] CreateTeamOptions(int teamCount)
        {
            string[] options = new string[teamCount];
            for (int i = 0; i < teamCount; i++)
            {
                options[i] = $"Team {i + 1}";
            }

            return options;
        }

        private void SetData<TEnum>(TMP_Dropdown dropdown)
        {
            dropdown.options.Clear();
            foreach (var optionName in Enum.GetNames(typeof(TEnum)))
            {
                dropdown.options.Add(new TMP_Dropdown.OptionData(optionName));
            }

            dropdown.value = 0;
            dropdown.RefreshShownValue();
        }

        private void SetStartingMoneySliderData()
        {
            startingMoneySlider.minValue = _model.MinStartingMoney;
            startingMoneySlider.maxValue = _model.MaxStartingMoney;
        }

        private void OnRulesetChanged(int index) => _presenter.SelectRuleset((BattleRuleset)index);

        private void OnStartingMoneySliderChanged(float rawValue)
        {
            _presenter.SelectStartingMoney(rawValue);
        }

        public void Render()
        {
            for (int i = 0; i < slotRows.Length; i++)
            {
                SkirmishSlotSetup slot = _model.Slots[i];
                slotRows[i].Render(slot, _factions.IndexOf(slot.Faction), _palette.GetColor(slot.ColorIndex),
                    _palette.GetName(slot.ColorIndex),
                    CreateRowState(i));
            }

            if (colorPalette.IsOpen)
            {
                if (CanSelectColor())
                    colorPalette.SetSelection(_model.Slots[_colorSlot].ColorIndex);
                else
                    CloseColorPalette();
            }

            bool canEditSettings = _model.CanEditSettings;
            planetButton.interactable = canEditSettings;
            planetPreviewButton.interactable = canEditSettings;
            mapSizeDropdown.interactable = canEditSettings;
            victoryConditionDropdown.interactable = canEditSettings;
            rulesetDropdown.interactable = canEditSettings;
            startingMoneySlider.interactable = canEditSettings;
            superWeaponsToggle.interactable = canEditSettings;
            planetLabel.text = PlanetDisplayNames.Get(_model.Planet);
            planetPreviewImage.texture = GetPlanetPreview(_model.Planet);
            PlanetMapProfileEntry profile = mapSettings.Profiles.Get(_model.Planet);
            generationPatternImage.texture = profile.Preview;
            patternNameText.text = profile.Archetype.DisplayName;
            mapSizeDropdown.SetValueWithoutNotify((int)_model.MapSize);
            victoryConditionDropdown.SetValueWithoutNotify((int)_model.VictoryCondition);
            rulesetDropdown.SetValueWithoutNotify((int)_model.Ruleset);
            startingMoneySlider.SetValueWithoutNotify(_model.StartingMoney);
            superWeaponsToggle.SetIsOnWithoutNotify(_model.SuperWeapons);
            startingMoneyText.text = $"${(int)_model.StartingMoney:N0}";
            int capacity = MapSizeSettings.MaxPlayers(_model.MapSize);
            activeSlotsText.text = SkirmishScreenText.ActiveSlots(_model, capacity);
            bool ready = SkirmishScreenText.IsReady(_model);
            readinessText.text = SkirmishScreenText.Readiness(_model, capacity);
            matchSummaryText.text = SkirmishScreenText.MatchSummary(_model, capacity, _lobbyStatus);
            readinessIndicator.color = ready ? new Color32(109, 184, 226, 255) : new Color32(210, 169, 94, 255);
            RenderStartButton();
        }

        // Offline and host: start (forced while a member is not ready). Lobby client: toggles its ready tick.
        private void RenderStartButton()
        {
            bool isClient = _model.IsOnline && !_model.IsHost;
            bool interactable = isClient ? _model.LocalMemberId != SkirmishModel.NO_MEMBER : _model.CanStart;
            startGameButton.interactable = interactable;
            startGameLabel.text = SkirmishScreenText.StartLabel(_model, _offlineStartLabel);
            startGameContent.alpha = interactable ? 1f : 0.38f;
        }

        private SkirmishSlotRowState CreateRowState(int slotIndex)
        {
            SkirmishSlotSetup slot = _model.Slots[slotIndex];
            Texture2D avatar = null;
            if (slot.IsHuman && _model.IsOnline && slot.SteamId != 0UL) _avatars.TryGetAvatar(slot.SteamId, out avatar);
            return SkirmishScreenText.CreateRowState(_model, slotIndex, avatar);
        }

        private void HandleOccupantChanged(int slotIndex, int optionIndex) =>
            _presenter.SelectSlotOccupant(slotIndex, (int)SkirmishScreenText.ToOccupant(_model, slotIndex, optionIndex));

        private void RaiseInviteRequested() => InviteRequested?.Invoke();

        public override void Hide()
        {
            CloseColorPalette();
            base.Hide();
        }

        public bool CloseColorPalette() => colorPalette.Close();

        private void OpenColorPalette(int slotIndex)
        {
            if (!_model.CanEditDetails(slotIndex)) return;

            SkirmishSlotSetup slot = _model.Slots[slotIndex];
            _colorSlot = slotIndex;
            _colorMember = slot.MemberId;
            _colorOccupant = slot.Occupant;
            colorPalette.Open(slotRows[slotIndex].ColorButton, slot.ColorIndex, GetColorSwapHint);
        }

        private string GetColorSwapHint(int colorIndex)
        {
            for (int i = 0; i < _model.Slots.Count; i++)
            {
                if (i != _colorSlot && _model.Slots[i].ColorIndex == colorIndex)
                    return $"   ·   Swaps with slot {i + 1:00}";
            }

            return string.Empty;
        }

        private bool CanSelectColor()
        {
            SkirmishSlotSetup slot = _model.Slots[_colorSlot];
            return slot.MemberId == _colorMember && slot.Occupant == _colorOccupant && _model.CanEditDetails(_colorSlot);
        }

        private void SelectColor(int colorIndex)
        {
            if (CanSelectColor()) _presenter.SelectSlotColor(_colorSlot, colorIndex);
        }

        public Texture2D GetPlanetPreview(PlanetType planet) => planet switch
        {
            PlanetType.Coruscant => coruscantPreview,
            PlanetType.Kamino => kaminoPreview,
            _ => planetPreviews.Dictionary[planet]
        };

        public void RestorePlanetFocus()
        {
            if (IsVisible && _model.CanEditSettings) _planetOpener.Select();
        }

        private void OpenPlanetSelection()
        {
            _planetOpener = planetButton;
            PlanetSelectionRequested();
        }

        private void OpenPlanetPreviewSelection()
        {
            _planetOpener = planetPreviewButton;
            PlanetSelectionRequested();
        }

        private void OnDestroy()
        {
            Dispose();
        }
    }
}
