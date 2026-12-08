using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    [Serializable]
    public sealed class PlanetMapProfileEntry
    {
        [field: SerializeField] public PlanetType Planet { get; private set; }
        [field: SerializeField] public MapArchetype Archetype { get; private set; }
        [field: SerializeField] public PlanetBiome Biome { get; private set; }
        [field: SerializeField] public Texture2D Preview { get; private set; }
        [field: SerializeField] public PlanetDecorationSet Decorations { get; private set; }
        [field: SerializeField] public bool OverrideSeed { get; private set; }
        [field: SerializeField] public int PlanetSeed { get; private set; }
        [field: SerializeField, Min(0)] public int AdditionalRelayPairs { get; private set; }
        [field: SerializeField, Min(0)] public int AdditionalHazardPairs { get; private set; }
        [field: SerializeField, Tooltip("A nebula may cover this planet's main relay (1 in 4 of the player's battles here, CenterNebulaBag); otherwise nebulas stay on outer relays.")]
        public bool NebulaOnMainRelay { get; private set; }

        public int GetSeed() => OverrideSeed ? PlanetSeed : MapPlanetSeed.FromPlanet(Planet);
    }
}
