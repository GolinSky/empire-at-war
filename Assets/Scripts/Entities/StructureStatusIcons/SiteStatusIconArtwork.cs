using System;
using UnityEngine;

namespace EmpireAtWar.Entities.StructureStatusIcons
{
    [Serializable]
    public sealed class SiteStatusIconArtwork
    {
        [SerializeField] private Sprite captured;
        [SerializeField] private Sprite destroyed;
        [SerializeField] private Sprite buildAvailable;

        public Sprite GetSprite(SiteStatusIconState state) => state switch
        {
            SiteStatusIconState.Captured => captured,
            SiteStatusIconState.Destroyed => destroyed,
            SiteStatusIconState.BuildAvailable => buildAvailable,
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };

        public Color GetColor(SiteStatusIconState state) => state switch
        {
            SiteStatusIconState.Captured => new Color32(210, 169, 94, 255),
            SiteStatusIconState.Destroyed => new Color32(232, 110, 108, 255),
            SiteStatusIconState.BuildAvailable => new Color32(109, 184, 226, 255),
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
    }
}
