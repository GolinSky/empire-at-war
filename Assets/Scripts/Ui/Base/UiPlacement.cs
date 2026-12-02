using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Base
{
    public sealed class UiPlacement : MonoBehaviour, IUiPlacement
    {
        [SerializeField] private Canvas defaultCanvas;
        [SerializeField] private Canvas dynamicCanvas;
        [SerializeField] private Canvas popupCanvas;
        [SerializeField] private Canvas feedbackCanvas;
        [SerializeField] private Transform miniMapSlot;
        [SerializeField] private Transform buildPipelineSlot;
        [SerializeField] private Transform economySlot;
        [SerializeField] private UiContentLayout factionLayout;
        [SerializeField] private UiContentLayout shipLayout;
        [SerializeField] private Canvas shipLayoutCanvas;
        [SerializeField] private GraphicRaycaster shipLayoutRaycaster;
        [SerializeField] private Transform contextualSlot;
        [SerializeField] private Transform endGameSlot;
        [SerializeField] private Transform modalSlot;
        [SerializeField] private Transform tooltipSlot;
        [SerializeField] private Transform fadeSlot;

        // Indexed by UiSlot. Resolved once, on the first call, as the former type map was: the ship and faction
        // layouts swap their scroll content later, and screens created after that still get the original parent.
        private Transform[] _parents;

        public Canvas DefaultCanvas => defaultCanvas;
        public Canvas DynamicCanvas => dynamicCanvas;
        public Canvas FeedbackCanvas => feedbackCanvas;
        public Transform ContextualSlot => contextualSlot;
        public UiContentLayout FactionLayout => factionLayout;
        public UiContentLayout ShipLayout => shipLayout;
        public Canvas ShipLayoutCanvas => shipLayoutCanvas;
        public GraphicRaycaster ShipLayoutRaycaster => shipLayoutRaycaster;

        public Transform GetParent(UiSlot slot)
        {
            if (_parents == null)
            {
                _parents = new Transform[]
                {
                    defaultCanvas.transform,
                    dynamicCanvas.transform,
                    feedbackCanvas.transform,
                    modalSlot,
                    tooltipSlot,
                    economySlot,
                    factionLayout.Viewport,
                    shipLayout.Content,
                    miniMapSlot,
                    buildPipelineSlot,
                    contextualSlot,
                    endGameSlot,
                    fadeSlot
                };
            }

            return _parents[(int)slot];
        }
    }
}
