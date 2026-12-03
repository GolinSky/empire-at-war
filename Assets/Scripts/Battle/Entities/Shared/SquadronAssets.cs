namespace EmpireAtWar.Battle.Entities
{
    public static class SquadronAssets
    {
        public static string GetDataKey(SquadronType type) => type + "SquadronData";

        public static string GetViewKey(SquadronType type) => type + "SquadronView";
    }
}
