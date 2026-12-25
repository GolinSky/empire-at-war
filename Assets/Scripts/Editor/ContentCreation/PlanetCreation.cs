using System.Linq;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Editor.Validation;
using EmpireAtWar.Ui.Menu.Skirmish;
using UnityEngine;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>A planet in the catalog and in the gallery of the setup screens. Prefab, archetype and pictures stay empty.</summary>
    public static class PlanetCreation
    {
        public static CreatedContent Create(ContentAssets content, string name, string folder)
        {
            ContentIdentity identity = ContentIdentity.Create("planet", name,
                content.GetPlanets().Select(planet => (int)planet.PlanetType), content.GetPlanets().Select(planet => planet.Key));
            string path = ContentAssetWriter.GetFreePath(folder, identity.Key + nameof(PlanetDefinition));

            PlanetDefinition definition = ContentAssetWriter.Create<PlanetDefinition>(path, asset =>
            {
                asset.FindProperty("planetType").intValue = identity.Id;
                asset.FindProperty("key").stringValue = identity.Key;
                asset.FindProperty("displayName").stringValue = identity.DisplayName;
                // A stable hash of the key: with one shared seed every new planet would get the same layout pattern.
                asset.FindProperty("seed").intValue = Animator.StringToHash(identity.Key);
            });
            ContentAssetWriter.AppendRow(content.Planets, "planets", row => row.objectReferenceValue = definition);
            ContentAssetWriter.AppendRow(content.PlanetGallery, "entries", row =>
            {
                row.boxedValue = new PlanetGalleryEntry();
                row.FindPropertyRelative("planet").objectReferenceValue = definition;
            });
            return new CreatedContent(identity, definition);
        }
    }
}
