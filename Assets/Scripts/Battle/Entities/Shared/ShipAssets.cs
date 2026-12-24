namespace EmpireAtWar.Battle.Entities
{
    public static class ShipAssets
    {
        // Ship prefab address: "<ShipType>" + "ShipView".
        public const string VIEW_SUFFIX = "ShipView";

        public static string GetViewKey(ShipType type) => UnitKeys.Get(type) + VIEW_SUFFIX;
    }
}
