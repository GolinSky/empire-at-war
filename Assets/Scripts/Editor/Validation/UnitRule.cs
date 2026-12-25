using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor.AI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;
using SquadronEntity = EmpireAtWar.Battle.Entities.Squadrons.Squadron;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Every ship and squadron definition names assets the game can load, and its view prefab can spawn.</summary>
    public sealed class UnitRule : IContentRule
    {
        public const string DATA = "unit.data";
        public const string VIEW = "unit.view";
        public const string PREVIEW = "unit.preview";
        public const string ICON = "unit.icon";
        public const string ADDRESSABLE = "unit.addressable";
        public const string BAKED = "unit.baked-summary";
        public const string ABILITY = "unit.ability";

        public IEnumerable<ContentFinding> Check(ContentAssets content) =>
            content.GetShips().SelectMany(ship => CheckShip(content, ship))
                .Concat(content.GetSquadrons().SelectMany(squadron => CheckSquadron(content, squadron)));

        private static IEnumerable<ContentFinding> CheckShip(ContentAssets content, ShipDefinition definition)
        {
            ShipData data = ContentAssets.LoadReferenced<ShipData>(definition.Data.AssetGUID);
            ShipEntity view = ContentAssets.LoadComponent<ShipEntity>(definition.View);
            IEnumerable<ContentFinding> findings = CheckReferences(content, definition, definition.Data, data, view);
            if (data != null)
            {
                findings = findings.Concat(CheckAbilities(content, definition, data, data.Abilities));
            }

            if (view == null)
            {
                return findings;
            }

            if (view.Bindings == null)
            {
                return findings.Append(NoBindings(view));
            }

            AbilityUnitParts parts = data == null ? AbilityUnitParts.None : GetAbilityParts(content, data.Abilities);
            findings = findings.Concat(CheckPrefab(view)).Concat(CheckShipComponents(view, parts));
            return data == null
                ? findings
                : findings.Concat(EntityPrefabContract.CheckHangar(view.gameObject, view.Bindings, data.HangarBays.Count))
                    .Concat(CheckLoadout(definition, data, data.WeaponLoadout, view));
        }

        private static IEnumerable<ContentFinding> CheckSquadron(ContentAssets content, SquadronDefinition definition)
        {
            SquadronData data = ContentAssets.LoadReferenced<SquadronData>(definition.Data.AssetGUID);
            SquadronEntity view = ContentAssets.LoadComponent<SquadronEntity>(definition.View);
            IEnumerable<ContentFinding> findings = CheckReferences(content, definition, definition.Data, data, view);
            if (data != null)
            {
                findings = findings.Concat(CheckAbilities(content, definition, data, data.Abilities));
            }

            if (view == null)
            {
                return findings;
            }

            if (view.Bindings == null)
            {
                return findings.Append(NoBindings(view));
            }

            AbilityUnitParts parts = data == null ? AbilityUnitParts.None : GetAbilityParts(content, data.Abilities);
            findings = findings.Concat(CheckPrefab(view)).Concat(CheckSquadronComponents(view, parts));
            return data == null
                ? findings
                : findings.Concat(CheckLoadout(definition, data, data.WeaponLoadout, view))
                    .Concat(CheckMemberCount(definition, data, view));
        }

        private static IEnumerable<ContentFinding> CheckReferences(ContentAssets content, UnitDefinition definition,
            AssetReference dataReference, Object data, Component view)
        {
            if (data == null)
            {
                yield return ContentFinding.Error(DATA, definition, $"{definition.Key}: no data asset of the right type");
            }
            else if (!content.IsAddressable(dataReference.AssetGUID))
            {
                yield return NotAddressable(definition, data);
            }

            if (view == null)
            {
                yield return ContentFinding.Error(VIEW, definition, $"{definition.Key}: no view prefab with the unit component");
            }
            else if (!content.IsAddressable(definition.View.AssetGUID))
            {
                yield return NotAddressable(definition, view);
            }

            UnitSpawnView preview = ContentAssets.LoadComponent<UnitSpawnView>(definition.ReinforcementPreview);
            if (preview == null)
            {
                yield return ContentFinding.Error(PREVIEW, definition,
                    $"{definition.Key}: no placement preview prefab with a {nameof(UnitSpawnView)}");
            }
            else if (!content.IsAddressable(definition.ReinforcementPreview.AssetGUID))
            {
                yield return NotAddressable(definition, preview);
            }

            if (definition.Icon == null)
            {
                yield return ContentFinding.Error(ICON, definition, $"{definition.Key}: no icon");
            }
        }

        private static IEnumerable<ContentFinding> CheckPrefab(EntityView view) =>
            EntityPrefabContract.CheckHealthUnits(view.gameObject)
                .Concat(EntityPrefabContract.CheckInjectables(view.gameObject, view.Bindings))
                .Concat(EntityPrefabContract.CheckWeaponMounts(view.gameObject));

        private static IEnumerable<ContentFinding> CheckAbilities(ContentAssets content, UnitDefinition definition,
            Object data, IReadOnlyList<ShipAbilityId> abilities) =>
            abilities.Where(id => content.ShipAbilities.Abilities.All(row => row.Id != id))
                .Select(id => ContentFinding.Error(ABILITY, data,
                    $"{definition.Key}: ability id {(int)id} is not in the {nameof(ShipAbilityCatalog)}"));

        // Reads the rows directly: an unknown id is its own finding and must not stop the other checks.
        private static AbilityUnitParts GetAbilityParts(ContentAssets content, IReadOnlyList<ShipAbilityId> abilities) =>
            content.ShipAbilities.Abilities.Where(row => abilities.Contains(row.Id) && row.Definition.Settings != null)
                .Aggregate(AbilityUnitParts.None, (parts, row) => parts | row.Definition.Settings.UnitParts);

        // Mirrors ShipInstaller.
        private static IEnumerable<ContentFinding> CheckShipComponents(ShipEntity view, AbilityUnitParts parts)
        {
            EntityBindings bindings = view.Bindings;
            IEnumerable<ContentFinding> findings = EntityPrefabContract.CheckComponents(view,
                (nameof(bindings.Selection), bindings.Selection),
                (nameof(bindings.Health), bindings.Health),
                (nameof(bindings.Radar), bindings.Radar),
                (nameof(bindings.Weapons), bindings.Weapons),
                (nameof(bindings.FogVisibility), bindings.FogVisibility),
                (nameof(bindings.ShipMove), new[] { bindings.ShipMove }),
                (nameof(bindings.AudioShip), new[] { bindings.AudioShip }),
                (nameof(bindings.AudioDialog), new[] { bindings.AudioDialog }),
                (nameof(UnitRenderStateComponent), bindings.Injectables.OfType<UnitRenderStateComponent>()),
                (nameof(ShipEngineGlowComponent), bindings.Injectables.OfType<ShipEngineGlowComponent>()));
            if ((parts & AbilityUnitParts.GravityWellEmitter) != 0)
            {
                findings = findings.Concat(EntityPrefabContract.CheckComponents(view,
                    (nameof(bindings.GravityWellEmitter), new[] { bindings.GravityWellEmitter })));
            }

            if ((parts & AbilityUnitParts.Cloak) != 0)
            {
                findings = findings.Concat(EntityPrefabContract.CheckComponents(view,
                    (nameof(bindings.Cloak), new[] { bindings.Cloak })));
            }

            return findings;
        }

        // Mirrors SquadronInstaller.
        private static IEnumerable<ContentFinding> CheckSquadronComponents(SquadronEntity view, AbilityUnitParts parts)
        {
            EntityBindings bindings = view.Bindings;
            IEnumerable<ContentFinding> findings = EntityPrefabContract.CheckComponents(view,
                (nameof(bindings.Radar), bindings.Radar),
                (nameof(bindings.Weapons), bindings.Weapons),
                (nameof(bindings.FogVisibility), bindings.FogVisibility),
                (nameof(bindings.SquadronHealth), new[] { bindings.SquadronHealth }),
                (nameof(bindings.SquadronFlight), new[] { bindings.SquadronFlight }),
                (nameof(bindings.SquadronIcon), new[] { bindings.SquadronIcon }),
                (nameof(bindings.AudioDialog), new[] { bindings.AudioDialog }));
            return (parts & AbilityUnitParts.SFoils) != 0
                ? findings.Concat(EntityPrefabContract.CheckComponents(view,
                    (nameof(bindings.SFoils), new[] { bindings.SFoils })))
                : findings;
        }

        private static IEnumerable<ContentFinding> CheckLoadout(UnitDefinition definition, Object data,
            IReadOnlyList<WeaponLoadoutEntry> loadout, EntityView view)
        {
            // An empty mount is its own finding and stops the count.
            if (EntityPrefabContract.CheckWeaponMounts(view.gameObject).Any())
            {
                yield break;
            }

            IEnumerable<(WeaponType, int)> mounted = WeaponLoadoutBaker.DeriveLoadout(view.gameObject)
                .Select(entry => (entry.WeaponType, entry.Count));
            if (!new HashSet<(WeaponType, int)>(mounted).SetEquals(loadout.Select(entry => (entry.WeaponType, entry.Count))))
            {
                yield return ContentFinding.Error(BAKED, data,
                    $"{definition.Key}: the baked weapon loadout differs from the weapons on {view.name}; bake it again");
            }
        }

        private static IEnumerable<ContentFinding> CheckMemberCount(UnitDefinition definition, SquadronData data, EntityView view)
        {
            if (view.Bindings.SquadronHealth != null && WeaponLoadoutBaker.DeriveMemberCount(view.gameObject) != data.MemberCount)
            {
                yield return ContentFinding.Error(BAKED, data,
                    $"{definition.Key}: the baked member count differs from the fighters on {view.name}; bake it again");
            }
        }

        private static ContentFinding NoBindings(EntityView view) => ContentFinding.Error(EntityPrefabContract.COMPONENTS,
            view, $"{view.name}: the view has no {nameof(EntityBindings)}");

        private static ContentFinding NotAddressable(UnitDefinition definition, Object asset) =>
            ContentFinding.Error(ADDRESSABLE, asset, $"{definition.Key}: {asset.name} is not Addressable, so the game cannot load it");
    }
}
