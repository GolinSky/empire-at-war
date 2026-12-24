namespace EmpireAtWar.Battle.Entities
{
    public static class SquadronAssets
    {
        public static string GetDataKey(SquadronType type) => UnitKeys.Get(type) + "SquadronData";

        public static string GetViewKey(SquadronType type) => UnitKeys.Get(type) + "SquadronView";
    }
}
