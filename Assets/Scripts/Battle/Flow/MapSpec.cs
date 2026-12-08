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
        /// <summary>The first nebula covers the main relay; drawn once by <see cref="CenterNebulaPicker"/>.</summary>
        public bool CenterNebula { get; }

        public MapSpec(MapType type, PlanetType planet, MapSize size, int seed = 0, bool centerNebula = false)
        {
            Type = type;
            Planet = planet;
            Size = size;
            Seed = seed;
            CenterNebula = centerNebula;
        }
    }
}
