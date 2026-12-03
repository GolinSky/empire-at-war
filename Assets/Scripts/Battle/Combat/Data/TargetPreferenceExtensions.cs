using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    public static class TargetPreferenceExtensions
    {
        public static bool Prefers(this TargetPreference preference, ShipClass targetClass) =>
            preference == TargetPreference.Any || preference == TargetPreference.Strikecraft == targetClass.IsStrikecraft();
    }
}
