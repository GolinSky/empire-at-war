namespace EmpireAtWar.Battle.Map
{
    /// <summary>Footprint radii of the spawned zone and site prefabs, which own these values.</summary>
    public readonly struct MapFeatureRadii
    {
        public float Zone { get; }
        public float MainZone { get; }
        public float MiningSite { get; }
        /// <summary>Hull radius of the Merchant Space Dock, not its capture range.</summary>
        public float Dock { get; }

        public MapFeatureRadii(float zone, float miningSite, float mainZone, float dock)
        {
            Dock = dock;
            Zone = zone;
            MainZone = mainZone;
            MiningSite = miningSite;
        }
    }
}
