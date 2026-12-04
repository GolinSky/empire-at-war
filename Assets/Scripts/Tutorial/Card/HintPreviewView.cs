using UnityEngine;

namespace EmpireAtWar.Tutorial.Card
{
    /// <summary>
    /// Root of an authored still picture of a HUD element, shown on the hint card so the player knows what to look
    /// for. Its prefab holds visual components only; a <see cref="Hints.HintDefinition"/> references the prefab.
    /// </summary>
    public sealed class HintPreviewView : MonoBehaviour
    {
        public void Show() => gameObject.SetActive(true);

        public void Hide() => gameObject.SetActive(false);
    }
}
