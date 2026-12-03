using System;
using UnityEngine;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    [Serializable]
    public sealed class IconEntry
    {
        [SerializeField] private Sprite sprite;

        [SerializeField] private string key;

        public string Key => key;
        public Sprite Sprite => sprite;
    }
}
