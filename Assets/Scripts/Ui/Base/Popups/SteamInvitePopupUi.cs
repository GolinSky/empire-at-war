using EmpireAtWar.Entities.MainMenu.Online;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
using UnityEngine;

namespace EmpireAtWar.Ui.Base.Popups
{
    public sealed class SteamInvitePopupUi : BaseUi
    {
        [SerializeField] private SteamInviteView inviteView;

        [SerializeField] private TooltipHoverView tooltipHover;

        public override UiSlot Slot => UiSlot.Modal;

        public TooltipHoverView TooltipHover => tooltipHover;
        public SteamInviteView InviteView => inviteView;
    }
}
