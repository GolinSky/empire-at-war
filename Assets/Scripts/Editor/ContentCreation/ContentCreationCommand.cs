using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Editor.Validation;
using EmpireAtWar.Ui.Menu.Skirmish;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>
    /// Adds content to the open project from <c>Assets/Create/RTS</c> or with <c>unity command rts_core_create_content</c>.
    /// </summary>
    public static class ContentCreationCommand
    {
        private const string MENU = "Assets/Create/RTS/";

        /// <summary>Ship classes with a hull size; strikecraft and structures are not ships.</summary>
        internal static readonly string[] SHIP_CLASSES = Enum.GetValues(typeof(ShipClass)).Cast<ShipClass>()
            .Where(shipClass => shipClass.HullTier() > 0).OrderBy(shipClass => shipClass.HullTier())
            .Select(shipClass => shipClass.ToString()).ToArray();

        [MenuItem(MENU + "Faction")]
        private static void CreateFaction() => ContentCreationWindow.Open(ContentKind.Faction);

        [MenuItem(MENU + "Ship")]
        private static void CreateShip() => ContentCreationWindow.Open(ContentKind.Ship);

        [MenuItem(MENU + "Squadron")]
        private static void CreateSquadron() => ContentCreationWindow.Open(ContentKind.Squadron);

        [MenuItem(MENU + "Weapon Type")]
        private static void CreateWeaponType() => ContentCreationWindow.Open(ContentKind.WeaponType);

        [MenuItem(MENU + "Weapon")]
        private static void CreateWeapon() => ContentCreationWindow.Open(ContentKind.Weapon);

        [MenuItem(MENU + "Damage Type")]
        private static void CreateDamageType() => ContentCreationWindow.Open(ContentKind.DamageType);

        [MenuItem(MENU + "Planet")]
        private static void CreatePlanet() => ContentCreationWindow.Open(ContentKind.Planet);

        [CliCommand("rts_core_create_content", "Creates a faction, ship, squadron, weapon type, weapon, damage type or planet with a free id and registers it. rts_core_validate_content then lists what it still needs.")]
        public static object CreateFromCli(
            [CliArg("kind", "faction, ship, squadron, weapon_type, weapon, damage_type or planet.", Required = true)] string kind,
            [CliArg("name", "Name the player reads; the key is the name without spaces.", Required = true)] string name,
            [CliArg("faction", "Key of the owning faction; ships and squadrons only.")] string faction = "",
            [CliArg("family", "Key of the weapon type; weapons only.")] string family = "",
            [CliArg("ship_class", "Size class, Corvette to Dreadnought; ships only.")] string shipClass = "")
        {
            CreatedContent created = Create(Parse<ContentKind>("kind", kind.Replace("_", ""), Enum.GetNames(typeof(ContentKind))),
                name, faction, family, shipClass);
            return new { id = created.Id, key = created.Key, assets = created.Assets.Select(AssetDatabase.GetAssetPath).ToArray() };
        }

        /// <summary>Creates the content in the project's own catalogs and saves it.</summary>
        internal static CreatedContent Create(ContentKind kind, string name, string factionKey, string familyKey, string shipClass)
        {
            ContentAssets content = ContentAssets.Load();
            RequireRoots(content, kind);
            CreatedContent created = Create(content, kind, name, factionKey, familyKey, shipClass);
            AssetDatabase.SaveAssets();
            return created;
        }

        private static CreatedContent Create(ContentAssets content, ContentKind kind, string name, string factionKey,
            string familyKey, string shipClass)
        {
            switch (kind)
            {
                case ContentKind.Faction:
                    return FactionCreation.Create(content, name, ContentFolders.ForFaction(content, name),
                        ContentFolders.ForFleetJobs(content, name));
                case ContentKind.Ship:
                    FactionDefinition shipOwner = GetFaction(content, factionKey);
                    return UnitCreation.CreateShip(content, GetAddressables(), name, shipOwner,
                        Parse<ShipClass>("ship class", shipClass, SHIP_CLASSES), ContentFolders.ForShip(content, shipOwner));
                case ContentKind.Squadron:
                    FactionDefinition squadronOwner = GetFaction(content, factionKey);
                    return UnitCreation.CreateSquadron(content, GetAddressables(), name, squadronOwner,
                        ContentFolders.ForSquadron(content, squadronOwner));
                case ContentKind.WeaponType:
                    return WeaponCreation.CreateFamily(content.Weapons, content.DamageMatrix, name);
                case ContentKind.Weapon:
                    return WeaponCreation.CreateWeapon(content.Weapons, name, GetFamily(content.Weapons, familyKey));
                case ContentKind.DamageType:
                    return WeaponCreation.CreateDamageType(content.DamageMatrix, name);
                case ContentKind.Planet:
                    return PlanetCreation.Create(content, name, ContentFolders.ForPlanet(content, name));
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        // Only the tables this kind writes to, so a project can be filled step by step.
        private static void RequireRoots(ContentAssets content, ContentKind kind)
        {
            Type[] needed = kind switch
            {
                ContentKind.Faction => new[] { typeof(FactionCatalog) },
                ContentKind.Ship => new[] { typeof(FactionCatalog), typeof(UnitCatalog) },
                ContentKind.Squadron => new[] { typeof(FactionCatalog), typeof(UnitCatalog) },
                ContentKind.WeaponType => new[] { typeof(WeaponsData), typeof(DamageMatrixData) },
                ContentKind.Weapon => new[] { typeof(WeaponsData) },
                ContentKind.DamageType => new[] { typeof(DamageMatrixData) },
                ContentKind.Planet => new[] { typeof(PlanetCatalog), typeof(PlanetGallery) },
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
            };
            string[] missing = content.GetRoots().Where(root => root.Asset == null && needed.Contains(root.Type))
                .Select(root => root.Type.Name).ToArray();
            if (missing.Length > 0)
            {
                throw new ContentCreationException($"The project needs exactly one asset of: {string.Join(", ", missing)}.");
            }
        }

        private static AddressableAssetSettings GetAddressables()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            return settings != null ? settings : throw new ContentCreationException("The project has no Addressables settings.");
        }

        private static FactionDefinition GetFaction(ContentAssets content, string key)
        {
            FactionDefinition faction = content.GetFactions().FirstOrDefault(row => row.Key == key);
            return faction != null ? faction : throw Unknown("faction", key, content.GetFactions().Select(row => row.Key));
        }

        private static WeaponFamily GetFamily(WeaponsData weapons, string key)
        {
            WeaponFamilyRule family = weapons.Families.FirstOrDefault(rule => rule.Key == key);
            return family != null ? family.Family : throw Unknown("weapon type", key, weapons.Families.Select(rule => rule.Key));
        }

        private static T Parse<T>(string label, string value, string[] allowed) where T : struct, Enum
        {
            string match = allowed.FirstOrDefault(option => string.Equals(option, value, StringComparison.OrdinalIgnoreCase));
            return match != null ? Enum.Parse<T>(match) : throw Unknown(label, value, allowed);
        }

        private static ContentCreationException Unknown(string label, string value, IEnumerable<string> allowed) =>
            new ContentCreationException($"Unknown {label} '{value}'. Use one of: {string.Join(", ", allowed)}.");
    }
}
