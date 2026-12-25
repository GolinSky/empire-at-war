using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Editor.Validation;
using UnityEditor;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>Where new assets go: beside the ones the catalogs already hold.</summary>
    public static class ContentFolders
    {
        private const string DEFAULT_ROOT = "Assets/Settings/Data/";

        public static string ForFaction(ContentAssets content, string name) =>
            GetFolder(content.GetFactions(), ContentIdentity.ToKey(name), "Faction");

        public static string ForFleetJobs(ContentAssets content, string name) =>
            GetFolder(content.GetFactions().Select(faction => faction.FleetJobs).Where(jobs => jobs != null),
                ContentIdentity.ToKey(name), "FleetJobs");

        public static string ForShip(ContentAssets content, FactionDefinition owner) =>
            ForUnit(UnitCreation.GetRoster(owner, content.GetShips()), content.GetShips(), owner, "Ship");

        public static string ForSquadron(ContentAssets content, FactionDefinition owner) =>
            ForUnit(UnitCreation.GetRoster(owner, content.GetSquadrons()), content.GetSquadrons(), owner, "Squadron");

        public static string ForPlanet(ContentAssets content, string name) =>
            GetFolder(content.GetPlanets(), ContentIdentity.ToKey(name), "Planet");

        // A roster can borrow a unit that lives with another faction, so the most common folder is the faction's own.
        private static string ForUnit(IEnumerable<UnitDefinition> roster, IEnumerable<UnitDefinition> catalog,
            FactionDefinition owner, string kind) =>
            ContentSiblings.GetMostCommon(roster.Select(GetAssetFolder)) ?? GetFolder(catalog, owner.Key, kind);

        /// <summary>The siblings' folder; when each owner has its own, a new one for this owner beside them.</summary>
        private static string GetFolder(IEnumerable<Object> siblings, string owner, string kind)
        {
            string[] folders = siblings.Select(GetAssetFolder).Distinct().ToArray();
            if (folders.Length < 2)
            {
                return folders.FirstOrDefault() ?? DEFAULT_ROOT + kind;
            }

            string parent = folders[0];
            while (!folders.All(folder => folder.StartsWith(parent + "/", StringComparison.Ordinal)))
            {
                parent = GetParent(parent);
            }

            return $"{parent}/{owner}";
        }

        private static string GetAssetFolder(Object asset) => GetParent(AssetDatabase.GetAssetPath(asset));

        private static string GetParent(string path) => path.Substring(0, path.LastIndexOf('/'));
    }
}
