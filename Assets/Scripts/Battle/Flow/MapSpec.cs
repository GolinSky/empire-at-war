using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class MapSpec
    {
        public MapType Type { get; }
        public PlanetType Planet { get; }
        public MapSize Size { get; }
        /// <summary>Seeds the generated layout; only <see cref="MapType.Full"/> maps use it.</summary>
        public int Seed { get; }
        /// <summary>The generated map holds a Merchant Space Dock; false in every mode but Skirmish and in Skirmish
        /// saves older than the dock, whose maps rebuild without it.</summary>
        public bool HasDock { get; }

        public MapSpec(MapType type, PlanetType planet, MapSize size, int seed = 0, bool hasDock = false)
        {
            HasDock = hasDock;
            Type = type;
            Planet = planet;
            Size = size;
            Seed = seed;
        }
    }
}
