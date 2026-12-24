using System;
using System.Linq;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Menu.Skirmish;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Base.Popups
{
    public sealed class PlanetSelectionPopupUi : BaseUi
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button selectButton;
        [SerializeField] private TMP_InputField searchInput;
        [SerializeField] private ScrollRect scrollRect;
        [SerializeField] private PlanetSelectionCardView cardPrefab;
        [SerializeField] private TMP_Text countText;
        [SerializeField] private TMP_Text currentPlanetText;
        [SerializeField] private RawImage planetPreviewImage;
        [SerializeField] private RawImage generationPatternImage;
        [SerializeField] private TMP_Text patternNameText;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private PlanetGallery gallery;
        private ISkirmishModelObserver _model;
        private PlanetSelectionCardView[] _cards;
        private PlanetType _selectedPlanet;
        private bool _isInitialized;

        public event Action<int> PlanetSelected;
        public event Action CloseRequested;

        public override UiSlot Slot => UiSlot.Modal;

        public void Initialize(ISkirmishModelObserver model)
        {
            _model = model;
            _selectedPlanet = model.Planet;
            _cards = gallery.Entries.OrderBy(entry => entry.Planet.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(CreateCard).ToArray();
            closeButton.onClick.AddListener(Close);
            cancelButton.onClick.AddListener(Close);
            selectButton.onClick.AddListener(ConfirmPlanet);
            searchInput.onValueChanged.AddListener(Filter);
            _model.Changed += Render;
            _isInitialized = true;
            Render();
            Filter(string.Empty);
        }

        public override void Show()
        {
            base.Show();
            searchInput.Select();
            searchInput.ActivateInputField();
        }

        public void SetCovered(bool covered)
        {
            if (covered) searchInput.DeactivateInputField();
            else searchInput.Select();
        }

        public void Dispose()
        {
            if (!_isInitialized) return;
            _model.Changed -= Render;
            closeButton.onClick.RemoveListener(Close);
            cancelButton.onClick.RemoveListener(Close);
            selectButton.onClick.RemoveListener(ConfirmPlanet);
            searchInput.onValueChanged.RemoveListener(Filter);
            foreach (PlanetSelectionCardView card in _cards) card.Dispose();
            _isInitialized = false;
        }

        private void Render()
        {
            PlanetGalleryEntry selected = gallery.Get(_selectedPlanet);
            currentPlanetText.text = selected.Planet.DisplayName;
            planetPreviewImage.texture = selected.Picture;
            generationPatternImage.texture = selected.MapPattern;
            patternNameText.text = selected.Planet.Archetype.DisplayName;
            selectButton.interactable = _model.CanEditSettings;
            foreach (PlanetSelectionCardView card in _cards) card.Render(_selectedPlanet);
        }

        private void Filter(string query)
        {
            string term = query.Trim();
            int visible = 0;
            foreach (PlanetSelectionCardView card in _cards)
            {
                bool matches = card.Planet.DisplayName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                card.gameObject.SetActive(matches);
                if (matches) visible++;
            }
            countText.text = $"{visible} / {_cards.Length} planets";
            emptyState.SetActive(visible == 0);
            scrollRect.StopMovement();
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);
            scrollRect.verticalNormalizedPosition = 1f;
        }

        private PlanetSelectionCardView CreateCard(PlanetGalleryEntry entry)
        {
            PlanetSelectionCardView card = Instantiate(cardPrefab, scrollRect.content, false);
            card.Initialize(entry, SelectPlanet);
            return card;
        }

        private void SelectPlanet(PlanetType planet)
        {
            _selectedPlanet = planet;
            Render();
        }

        private void ConfirmPlanet() => PlanetSelected((int)_selectedPlanet);
        private void Close() => CloseRequested();
        private void OnDestroy() => Dispose();
    }
}
