using EmpireAtWar.Ui.Base;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Economy
{
    /// <summary>
    /// The controls bar shown while a reinforcement is dragged. It sits on the feedback canvas, which has no
    /// raycaster, so a unit can still be dropped underneath it.
    /// </summary>
    public sealed class PlacementControlsUi : BaseUi
    {
        [Tooltip("Aim, turn and reset entries; hidden for structures with a fixed rotation.")]
        [SerializeField] private GameObject[] rotationControls;

        public override UiSlot Slot => UiSlot.Feedback;

        public void ShowControls(bool isRotatable)
        {
            foreach (GameObject control in rotationControls)
            {
                control.SetActive(isRotatable);
            }

            Show();
        }
    }
}
