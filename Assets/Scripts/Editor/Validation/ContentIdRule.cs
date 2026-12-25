using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Ids and keys are saved, sent and logged: filled and unique inside each catalog.</summary>
    public sealed class ContentIdRule : IContentRule
    {
        public const string EMPTY_ROW = "id.empty-row";
        public const string DUPLICATE_ID = "id.duplicate-id";
        public const string DUPLICATE_KEY = "id.duplicate-key";
        public const string EMPTY_KEY = "id.empty-key";
        public const string NEGATIVE_FACTION = "id.negative-faction";
        public const string RESEARCH_DEFINITION = "id.research-definition";

        public IEnumerable<ContentFinding> Check(ContentAssets content)
        {
            (Object, int Id, string Key)[] ships = Rows(content.GetShips());
            (Object, int Id, string Key)[] squadrons = Rows(content.GetSquadrons());
            (Object Asset, int Id, string)[] factions = content.GetFactions()
                .Select(faction => ((Object)faction, (int)faction.FactionType, faction.Key)).ToArray();
            (Object, int, string)[] planets = content.GetPlanets()
                .Select(planet => ((Object)planet, (int)planet.PlanetType, planet.Key)).ToArray();
            (Object, int, string)[] weapons = content.Weapons.Weapons
                .Select(weapon => ((Object)content.Weapons, (int)weapon.WeaponType, weapon.Key)).ToArray();
            (Object, int, string)[] families = content.Weapons.Families
                .Select(family => ((Object)content.Weapons, (int)family.Family, family.Key)).ToArray();
            (Object, int, string)[] damageTypes = content.DamageMatrix.DamageTypes
                .Select(damage => ((Object)content.DamageMatrix, (int)damage.DamageType, damage.Key)).ToArray();
            (Object, int, string)[] platforms = content.DefendPlatforms.Platforms
                .Select(platform => ((Object)content.DefendPlatforms, (int)platform.PlatformType, platform.Key)).ToArray();
            (Object, int, string)[] facilities = content.MiningFacilities.Facilities
                .Select(facility => ((Object)content.MiningFacilities, (int)facility.FacilityType, facility.Key)).ToArray();
            (Object, int, string)[] superWeapons = content.SuperWeapons.SuperWeapons
                .Select(weapon => ((Object)content.SuperWeapons, (int)weapon.SuperWeaponType, weapon.Key)).ToArray();
            (Object, int, string)[] abilities = content.ShipAbilities.Abilities
                .Select(ability => ((Object)content.ShipAbilities, (int)ability.Id, ability.Definition.Key)).ToArray();
            (Object, int, string)[] research = content.GetFactions()
                .SelectMany(faction => faction.ResearchLines.Values).Select(line => line.Definition)
                .Where(definition => definition != null).Distinct()
                .Select(definition => ((Object)definition, (int)definition.ResearchType, definition.Key)).ToArray();

            return EmptyRows(content.Units, "ship", content.Units.Ships)
                .Concat(EmptyRows(content.Units, "squadron", content.Units.Squadrons))
                .Concat(EmptyRows(content.Factions, "faction", content.Factions.Factions))
                .Concat(EmptyRows(content.Planets, "planet", content.Planets.Planets))
                .Concat(Ids("ship", ships))
                .Concat(Ids("squadron", squadrons))
                .Concat(Keys("unit", ships.Concat(squadrons).ToArray()))
                .Concat(Ids("faction", factions)).Concat(Keys("faction", factions))
                .Concat(factions.Where(faction => faction.Id < 0).Select(faction => ContentFinding.Error(NEGATIVE_FACTION,
                    faction.Asset, $"Faction id {faction.Id} is negative")))
                .Concat(Ids("planet", planets)).Concat(Keys("planet", planets))
                .Concat(Ids("weapon", weapons)).Concat(Keys("weapon", weapons))
                .Concat(Ids("weapon family", families)).Concat(Keys("weapon family", families))
                .Concat(Ids("damage type", damageTypes)).Concat(Keys("damage type", damageTypes))
                .Concat(Ids("defend platform", platforms)).Concat(Keys("defend platform", platforms))
                .Concat(Ids("mining facility", facilities)).Concat(Keys("mining facility", facilities))
                .Concat(Ids("super weapon", superWeapons)).Concat(Keys("super weapon", superWeapons))
                .Concat(Ids("ability", abilities)).Concat(Keys("ability", abilities))
                .Concat(Ids("research line", research)).Concat(Keys("research line", research))
                .Concat(content.GetFactions().SelectMany(ResearchLines));
        }

        // The row number is what saves and the wire carry; the definition behind it must be the same line.
        private static IEnumerable<ContentFinding> ResearchLines(FactionDefinition faction) => faction.ResearchLines
            .Where(line => line.Value.Definition == null || line.Value.Definition.ResearchType != line.Key)
            .Select(line => ContentFinding.Error(RESEARCH_DEFINITION, faction,
                $"{faction.Key}: research row {(int)line.Key} has no definition with that id"));

        private static (Object, int, string)[] Rows(IEnumerable<UnitDefinition> definitions) =>
            definitions.Select(definition => ((Object)definition, definition.Id, definition.Key)).ToArray();

        private static IEnumerable<ContentFinding> EmptyRows(Object catalog, string kind, IReadOnlyList<Object> rows) =>
            Enumerable.Range(0, rows.Count).Where(index => rows[index] == null)
                .Select(index => ContentFinding.Error(EMPTY_ROW, catalog, $"The {kind} row {index} is empty"));

        // The first row keeps the id; every later one is the finding.
        private static IEnumerable<ContentFinding> Ids(string kind, (Object Asset, int Id, string Key)[] rows) =>
            rows.GroupBy(row => row.Id).SelectMany(group => group.Skip(1).Select(row => ContentFinding.Error(DUPLICATE_ID,
                row.Asset, $"The {kind} '{row.Key}' has id {row.Id}, which '{group.First().Key}' already uses")));

        private static IEnumerable<ContentFinding> Keys(string kind, (Object Asset, int Id, string Key)[] rows)
        {
            foreach ((Object asset, int id, string key) in rows)
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    yield return ContentFinding.Error(EMPTY_KEY, asset, $"The {kind} with id {id} has no key");
                }
            }

            foreach (IGrouping<string, (Object Asset, int Id, string Key)> group in rows
                         .Where(row => !string.IsNullOrWhiteSpace(row.Key)).GroupBy(row => row.Key))
            {
                foreach ((Object asset, int id, string key) in group.Skip(1))
                {
                    yield return ContentFinding.Error(DUPLICATE_KEY, asset,
                        $"The {kind} with id {id} has key '{key}', which id {group.First().Id} already uses");
                }
            }
        }
    }
}
