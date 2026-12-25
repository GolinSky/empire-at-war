using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Ui.Menu.Skirmish;
using UnityEngine;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Every planet can generate a map, stand in the battle and be picked on a setup screen.</summary>
    public sealed class PlanetRule : IContentRule
    {
        public const string PREFAB = "planet.prefab";
        public const string ARCHETYPE = "planet.archetype";
        public const string GALLERY = "planet.gallery";

        public IEnumerable<ContentFinding> Check(ContentAssets content)
        {
            foreach (PlanetDefinition planet in content.GetPlanets())
            {
                if (ContentAssets.LoadReferenced<GameObject>(planet.PrefabKey) == null)
                {
                    yield return ContentFinding.Error(PREFAB, planet, $"{planet.Key}: no planet prefab");
                }
                else if (!content.IsAddressable(planet.PrefabKey))
                {
                    yield return ContentFinding.Error(PREFAB, planet, $"{planet.Key}: the planet prefab is not Addressable");
                }

                if (planet.Archetype == null)
                {
                    yield return ContentFinding.Error(ARCHETYPE, planet, $"{planet.Key}: no map archetype");
                }

                PlanetGalleryEntry[] rows = content.PlanetGallery.Entries.Where(entry => entry.Planet == planet).ToArray();
                if (rows.Length != 1)
                {
                    yield return ContentFinding.Error(GALLERY, content.PlanetGallery,
                        $"{planet.Key}: {rows.Length} gallery rows, needs one");
                }
                else if (rows[0].Picture == null || rows[0].MapPattern == null)
                {
                    yield return ContentFinding.Error(GALLERY, content.PlanetGallery,
                        $"{planet.Key}: its gallery row has no picture or no map pattern");
                }
            }
        }
    }
}
