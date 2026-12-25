using EmpireAtWar.Core;
using System;
using UnityEngine;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Battle.Economy
{
    [Serializable]
    public class FactionData
    {
        [SerializeField] private string displayName;

        [SerializeField, TextArea] private string description;
        [SerializeField] private string role;
        [SerializeField] private string iconKey;
        [SerializeField] private bool isHero;
        [SerializeField, Tooltip("Only one may be queued, in reserve or alive at a time, as a hero (dreadnoughts).")]
        private bool isUnique;
        [SerializeField, Tooltip("Defend platforms only: unarmed, so the AI buys it to stand beside its armed platforms.")]
        private bool isRepairPlatform;

        public string Description => description;
        public string DisplayName => displayName;
        public string Role => role;
        public string IconKey => iconKey;
        public bool IsHero => isHero;
        public bool IsRepairPlatform => isRepairPlatform;
        /// <summary>One of this type may be queued, in reserve or alive at a time. Every hero is unique.</summary>
        public bool IsUnique => isHero || isUnique;
        [field:SerializeField] public string Name { get; private set; }
        [field:SerializeField] public int MaxCount { get; private set; }
        [field:SerializeField] public int AvailableLevel { get; private set; }
        [field:SerializeField] public int Price { get; private set; }
        [field:SerializeField] public int BuildTime { get; private set; }
        [field:SerializeField] public int UnitCapacity { get; private set; }
        [field:SerializeField] public Sprite Icon { get; private set; }

        internal FactionData WithIcon(IconEntry icon)
        {
            var data = (FactionData)MemberwiseClone();
            data.Icon = icon.Sprite;
            data.iconKey = icon.Key;
            return data;
        }
        
    }
}
