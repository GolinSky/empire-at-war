using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Hud.Map
{
    public sealed class MiniMapSquadronBadge : MonoBehaviour
    {
        private const string COUNT_FORMAT = "{0}";

        [SerializeField] private Image background;
        [SerializeField] private Image border;
        [SerializeField] private Image squadronIcon;
        [SerializeField] private TextMeshProUGUI countText;
        [SerializeField] private RectTransform rectTransform;

        private int _count;
        private Color _tint;
        private Color _backgroundColor;

        internal Vector2 Size => rectTransform.sizeDelta;

        private void Awake() => _backgroundColor = background.color;

        internal void Show(Vector2 position, Color tint, int count)
        {
            if (_count != count)
            {
                _count = count;
                countText.SetText(COUNT_FORMAT, count);
            }
            if (rectTransform.anchoredPosition != position) rectTransform.anchoredPosition = position;
            SetTint(tint);
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        internal void SetAlpha(float alpha)
        {
            Color tint = _tint;
            tint.a = alpha;
            SetTint(tint);
        }

        internal void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void SetTint(Color tint)
        {
            if (_tint == tint) return;
            _tint = tint;
            border.color = tint;
            squadronIcon.color = tint;
            countText.color = tint;
            Color fill = _backgroundColor;
            fill.a *= tint.a;
            background.color = fill;
        }
    }
}