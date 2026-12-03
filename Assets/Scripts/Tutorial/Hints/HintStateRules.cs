namespace EmpireAtWar.Tutorial.Hints
{
    public static class HintStateRules
    {
        /// <summary>
        /// A state the step's own first click enters (an order or ability waiting for its target, an open site
        /// panel). Its fix step is the first half of the step, so skip rules do not wait for it.
        /// </summary>
        public static bool IsEnteredByStep(HintStateId id) =>
            id == HintStateId.GuardTargeting || id == HintStateId.AttackMoveTargeting ||
            id == HintStateId.AbilityTargeting || id == HintStateId.MiningSiteSelected ||
            id == HintStateId.SatelliteSiteSelected;
    }
}
