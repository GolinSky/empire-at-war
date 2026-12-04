using UnityEngine;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public sealed class TooltipClock : IUiClock { public float DeltaTime => Time.unscaledDeltaTime; }
}
