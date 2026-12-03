using System;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Ui.Menu.Survival
{
    /// <summary>Survival faction dropdowns list every <see cref="FactionType"/> in declaration order.</summary>
    public static class SurvivalFactionOptions
    {
        public static FactionType FactionAt(int index) => (FactionType)Enum.GetValues(typeof(FactionType)).GetValue(index);

        public static int IndexOf(FactionType faction) => Array.IndexOf((FactionType[])Enum.GetValues(typeof(FactionType)), faction);
    }
}
