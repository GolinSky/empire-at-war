using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>
    /// One research line as every faction shares it. Its tiers, prices and effects belong to the faction:
    /// <see cref="FactionDefinition.ResearchLines"/>.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(ResearchDefinition), menuName = "Data/Factions/Research Definition")]
    public sealed class ResearchDefinition : Data
    {
        [Tooltip("Stable number in saves, network messages and faction data. Never change it.")]
        [SerializeField] private ResearchType researchType;
        [Tooltip("Text id in request ids and logs. Never change it.")]
        [SerializeField] private string key;
        [Tooltip("Gameplay its tiers drive beyond their stat effects.")]
        [SerializeField] private ResearchRule rule;
        [Tooltip("Economy lines come first in the HUD and have their own tutorial hints; the others are fleet research.")]
        [SerializeField] private bool isEconomy;
        [Tooltip("Among lines it can buy, the AI takes a higher number first, then the cheaper tier.")]
        [SerializeField, Min(0)] private int aiPriority;

        public ResearchType ResearchType => researchType;
        public string Key => key;
        public ResearchRule Rule => rule;
        public bool IsEconomy => isEconomy;
        public int AiPriority => aiPriority;
    }
}
