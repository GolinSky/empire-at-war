using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Editor.Validation;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>A faction with its AI fleet jobs asset, in the faction catalog. Both rosters and the job list stay empty.</summary>
    public static class FactionCreation
    {
        public static CreatedContent Create(ContentAssets content, string name, string folder, string fleetJobsFolder)
        {
            ContentIdentity identity = ContentIdentity.Create("faction", name,
                content.GetFactions().Select(faction => (int)faction.FactionType), content.GetFactions().Select(faction => faction.Key));
            string path = ContentAssetWriter.GetFreePath(folder, identity.Key + "Faction");
            string fleetJobsPath = ContentAssetWriter.GetFreePath(fleetJobsFolder, identity.Key + "FleetJobs");

            FleetTemplatesData templates = ContentSiblings.GetSharedAsset(content.GetFactions()
                .Where(faction => faction.FleetJobs != null).Select(faction => faction.FleetJobs.TemplatesData));
            FleetJobsData fleetJobs = ContentAssetWriter.Create<FleetJobsData>(fleetJobsPath, asset =>
            {
                asset.FindProperty("faction").intValue = identity.Id;
                asset.FindProperty("templates").objectReferenceValue = templates;
            });
            FactionDefinition definition = ContentAssetWriter.Create<FactionDefinition>(path, asset =>
            {
                asset.FindProperty("factionType").intValue = identity.Id;
                asset.FindProperty("key").stringValue = identity.Key;
                asset.FindProperty("displayName").stringValue = identity.DisplayName;
                asset.FindProperty("fleetJobs").objectReferenceValue = fleetJobs;
            });
            ContentAssetWriter.AppendRow(content.Factions, "factions", row => row.objectReferenceValue = definition);
            return new CreatedContent(identity, definition, fleetJobs);
        }
    }
}
