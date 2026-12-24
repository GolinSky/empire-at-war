using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    /// <summary>
    /// The planets a setup screen offers, with their pictures. Only the setup screens reference it, so the pictures
    /// stay out of the project start and the battle.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(PlanetGallery), menuName = "Data/Planet Gallery")]
    public sealed class PlanetGallery : Data
    {
        [SerializeField] private PlanetGalleryEntry[] entries = Array.Empty<PlanetGalleryEntry>();

        public IReadOnlyList<PlanetGalleryEntry> Entries => entries;

        public PlanetGalleryEntry Get(PlanetType planet)
        {
            foreach (PlanetGalleryEntry entry in entries)
            {
                if (entry.Planet.PlanetType == planet)
                {
                    return entry;
                }
            }

            throw new KeyNotFoundException($"No gallery pictures for planet {PlanetKeys.Get(planet)}.");
        }
    }
}
