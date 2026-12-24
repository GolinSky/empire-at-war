using System;
using System.Collections.Generic;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>All planets. A new planet is one <see cref="PlanetDefinition"/> added here.</summary>
    [CreateAssetMenu(fileName = nameof(PlanetCatalog), menuName = "Data/Planet Catalog")]
    public sealed class PlanetCatalog : Data
    {
        [SerializeField] private PlanetDefinition[] planets = Array.Empty<PlanetDefinition>();

        public IReadOnlyList<PlanetDefinition> Planets => planets;

        public PlanetDefinition Get(PlanetType planetType)
        {
            foreach (PlanetDefinition planet in planets)
            {
                if (planet.PlanetType == planetType)
                {
                    return planet;
                }
            }

            throw new InvalidOperationException($"No planet definition for planet id {(int)planetType}.");
        }

        public PlanetDefinition GetByKey(string key)
        {
            foreach (PlanetDefinition planet in planets)
            {
                if (planet.Key == key)
                {
                    return planet;
                }
            }

            throw new InvalidOperationException($"No planet definition with key '{key}'.");
        }
    }
}
