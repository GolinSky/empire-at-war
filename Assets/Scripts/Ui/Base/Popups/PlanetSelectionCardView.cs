using System;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Ui.Menu.Skirmish;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Base.Popups
{
    public sealed class PlanetSelectionCardView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private RawImage previewImage;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private GameObject selectedIndicator;
        [SerializeField] private Graphic selectionOutline;
        private Action<PlanetType> _selected;

        public PlanetDefinition Planet { get; private set; }

        public void Initialize(PlanetGalleryEntry entry, Action<PlanetType> selected)
        {
            Planet = entry.Planet;
            previewImage.texture = entry.Picture;
            nameText.text = $"{Planet.DisplayName}\n<size=70%>{Planet.Archetype.DisplayName}</size>";
            _selected = selected;
            button.onClick.AddListener(Select);
        }

        public void Render(PlanetType selected)
        {
            bool isSelected = Planet.PlanetType == selected;
            selectedIndicator.SetActive(isSelected);
            selectionOutline.enabled = isSelected;
            nameText.color = isSelected ? new Color32(210, 169, 94, 255) : new Color32(242, 240, 230, 255);
        }

        public void Dispose()
        {
            button.onClick.RemoveListener(Select);
            _selected = null;
        }

        private void Select() => _selected(Planet.PlanetType);
    }
}
