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
        /// <summary>A new Skirmish map: as many Merchant Space Docks as its size aims for.</summary>
        public const int NO_DOCK_LIMIT = int.MaxValue;

        /// <summary>Most Merchant Space Docks the generated map may hold. 0 in every mode but Skirmish and in Skirmish
        /// saves older than the dock; 1 in saves made while every map had one. Their maps rebuild unchanged.</summary>
        public int DockLimit { get; }

        public MapSpec(MapType type, PlanetType planet, MapSize size, int seed = 0, int dockLimit = 0)
        {
            DockLimit = dockLimit;
            Type = type;
            Planet = planet;
            Size = size;
            Seed = seed;
        }
    }
}
