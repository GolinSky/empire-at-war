using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Tutorial.Guided
{
    /// <summary>The units one enemy faction sends for a tutorial group.</summary>
    [Serializable]
    public sealed class TutorialFactionUnits
    {
        [SerializeField] private FactionType faction;
        [SerializeField] private TutorialUnitEntry[] units = new TutorialUnitEntry[0];

        public FactionType Faction => faction;
        public IReadOnlyList<TutorialUnitEntry> Units => units;
    }
}
