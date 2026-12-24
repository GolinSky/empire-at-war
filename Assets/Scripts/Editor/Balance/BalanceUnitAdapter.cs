using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.Balance
{
    public static class BalanceUnitAdapter
    {
        public const string SHIELD_REGEN_TIER_VALUE = "ShieldRegenTierValue/";

        public static void Register(BalanceRegistration registry, bool combatOnly = false)
        {
            FactionCatalog catalog = registry.Resolve<FactionCatalog>();
            UnitCatalog units = registry.Resolve<UnitCatalog>();
            foreach (FactionDefinition faction in catalog.Factions)
            {
                using (SerializedObject serialized = new SerializedObject(faction))
                {
                    RegisterRoster(registry, faction, serialized, "shipRoster", "ships", units,
                        unit => BalanceAssetResolver.Load<ShipData>(((ShipDefinition)unit).Data.AssetGUID), combatOnly);
                    RegisterRoster(registry, faction, serialized, "squadronRoster", "squadrons", units,
                        unit => BalanceAssetResolver.Load<SquadronData>(((SquadronDefinition)unit).Data.AssetGUID), combatOnly);
                }
            }
        }

        private static void RegisterRoster(BalanceRegistration registry, FactionDefinition faction, SerializedObject serialized,
            string rosterField, string roster, UnitCatalog units, Func<UnitDefinition, Object> resolve, bool combatOnly)
        {
            HashSet<int> ids = new HashSet<int>();
            foreach (SerializedProperty entry in BalanceRegistration.Elements(serialized.FindProperty(rosterField)))
            {
                UnitDefinition definition = (UnitDefinition)entry.FindPropertyRelative("unit").objectReferenceValue;
                if (definition == null)
                {
                    throw new InvalidOperationException($"Roster row without a unit: {faction.name}/{entry.propertyPath}");
                }

                int id = definition.Id;
                if (!units.TryGet(definition.TypeId, out _))
                {
                    throw new InvalidOperationException($"Unknown roster ID: {faction.name}/{id}");
                }

                if (!ids.Add(id))
                {
                    throw new InvalidOperationException($"Duplicate canonical key in {faction.name}/{rosterField}: {id}");
                }

                Object data = resolve(definition);
                BalanceUnitKind kind = definition.TypeId.IsShip ? BalanceUnitKind.Ship : BalanceUnitKind.Squadron;
                GameObject prefab = BalanceAssetResolver.Load<GameObject>(definition.View.AssetGUID);
                SerializedProperty value = entry.FindPropertyRelative("data");
                BalanceUnit unit = new BalanceUnit
                {
                    Id = faction.Key + "/" + roster + "/" + id,
                    Name = value.FindPropertyRelative(BalanceRegistration.Auto("Name")).stringValue,
                    Icon = (Sprite)value.FindPropertyRelative(BalanceRegistration.Auto("Icon")).objectReferenceValue,
                    Faction = faction.Key, Kind = kind, Data = data, Prefab = prefab,
                    Class = data is ShipData ship ? ship.ShipClass.ToString() : ((SquadronData)data).ShipClass.ToString()
                };
                registry.Units.Add(unit);
                Economy(registry, serialized, value.propertyPath + ".", roster + "/" + id + "/", unit, false);
                RegisterData(registry, unit, combatOnly);
                string topology = BalancePrefabBindings.Register(registry, unit);
                foreach (BalanceField field in registry.FieldsFor(data))
                    field.Dependency = topology;
            }
        }

        public static void Economy(BalanceRegistration registry, SerializedObject serialized, string path, string key, BalanceUnit unit, bool shared)
        {
            foreach (string name in new[] { "Price", "BuildTime", "UnitCapacity", "MaxCount", "AvailableLevel" })
            {
                BalanceField field = registry.Add(serialized.targetObject, key + name, path + BalanceRegistration.Auto(name), BalanceFieldGroup.Economy, unit.Name,
                    shared ? BalanceFieldOwner.SharedProfile : BalanceFieldOwner.FactionEntry, shared, new[] { unit }, serializedTarget: serialized);
                unit.Fields[name] = field.Key;
            }
        }

        private static void RegisterData(BalanceRegistration registry, BalanceUnit unit, bool combatOnly)
        {
            Object data = unit.Data;
            bool ship = data is ShipData;
            string combat = ship ? "Hull Shields ShieldRegenMultiplier ShieldRegenerateDelay Range Delay"
                : "MemberHull MemberShields LeaderHull LeaderShields ProtectLeaderUntilEscortsLost ShieldRegenFractionPerSecond ShieldRegenerateDelay LaserShieldDamageMultiplier HullRepairPerSecond Range Delay VisionRange";
            string movement = ship ? "Speed RotationSpeed TurnAcceleration HyperSpaceDuration BodyRotationMaxAngle NavigationRadius MinMoveCoefficient"
                : "CruiseSpeed CombatSpeed Acceleration TurnRate MaxBankAngle BankResponse Height FormationSpacing LoiterRadius NavigationRadius GuardRadius BreakDistance ExtendDistance";
            registry.AutoFields(data, "", "", combat, BalanceFieldGroup.Combat, unit.Name, BalanceFieldOwner.UnitData, false, new[] { unit });
            registry.AutoFields(data, "", "", movement, BalanceFieldGroup.Movement, unit.Name, BalanceFieldOwner.UnitData, false, new[] { unit });
            if (ship)
                registry.AutoFields(data, "", "", "HangarInitialDelay HangarLaunchInterval", BalanceFieldGroup.Hangar, unit.Name,
                    BalanceFieldOwner.UnitData, false, new[] { unit });
            registry.Add(data, "Abilities", ship ? "abilities" : BalanceRegistration.Auto("Abilities"), BalanceFieldGroup.Advanced, unit.Name,
                BalanceFieldOwner.UnitData, false, new[] { unit }, typeof(ShipAbilityId));
            if (ship)
            {
                registry.Add(data, "HangarMaxActive", BalanceRegistration.Auto("HangarMaxActive"), BalanceFieldGroup.Hangar, unit.Name,
                    BalanceFieldOwner.UnitData, false, new[] { unit }, minimum: -1);
                registry.Add(data, "HeightTier", BalanceRegistration.Auto("HeightTier"), BalanceFieldGroup.Movement, unit.Name,
                    BalanceFieldOwner.UnitData, false, new[] { unit }, typeof(ShipHeightTier));
                registry.Add(data, "ShieldRegenTier", BalanceRegistration.Auto("ShieldRegenTier"), BalanceFieldGroup.Combat, unit.Name,
                    BalanceFieldOwner.UnitData, false, new[] { unit }, typeof(ShieldRegenTier));
                using (SerializedObject serialized = new SerializedObject(data))
                {
                    ShieldRegenTiers(registry, (Object)serialized.FindProperty("shieldRegenTiers").objectReferenceValue, unit, ((ShipData)data).ShieldRegenTier);
                    if (!combatOnly) Hangar(registry, data, serialized.FindProperty("hangarBays"), "hangarBays", unit);
                }
            }
            foreach (BalanceField field in registry.FieldsFor(data)) unit.Fields[field.Stat] = field.Key;
        }

        // Every tier is indexed so a draft tier change can resolve its value; only the saved tier counts the unit as a user.
        private static void ShieldRegenTiers(BalanceRegistration registry, Object tiers, BalanceUnit unit, ShieldRegenTier saved)
        {
            foreach (ShieldRegenTier tier in Enum.GetValues(typeof(ShieldRegenTier)))
            {
                string name = tier.ToString();
                string member = char.ToLowerInvariant(name[0]) + name.Substring(1);
                string stat = SHIELD_REGEN_TIER_VALUE + (int)tier;
                BalanceField field = registry.Add(tiers, stat, member, BalanceFieldGroup.GlobalData, tiers.name + " / " + name + " shield regen (HP)",
                    BalanceFieldOwner.SharedProfile, true, tier == saved ? new[] { unit } : Array.Empty<BalanceUnit>());
                unit.Fields[stat] = field.Key;
            }
        }

        public static void Health(BalanceRegistration registry, Object data, SerializedProperty entries, string key, BalanceUnit unit)
        {
            HashSet<int> types = new HashSet<int>();
            foreach (SerializedProperty entry in BalanceRegistration.Elements(entries))
            {
                int id = entry.FindPropertyRelative("hardPointType").intValue;
                if (!types.Add(id)) throw new InvalidOperationException($"Duplicate hardpoint health type: {data.name}/{id}");
                foreach (string name in new[] { "health", "hullDamageMultiplier" })
                    registry.Add(data, key + "/" + id + "/" + name, entry.propertyPath + "." + name,
                        BalanceFieldGroup.Hardpoints, unit.Name + " / " + ((HardPointType)id), BalanceFieldOwner.UnitData,
                        unit.Kind == BalanceUnitKind.Structure, new[] { unit }, positive: name == "health");
            }
        }

        public static Dictionary<HardPoint, float> HardPointHealth(BalanceUnit unit, BalanceRegistration registry, BalanceDraft draft)
        {
            var data = (ShipData)unit.Data;
            HardPoint[] points = unit.Components.OfType<HealthComponent>().Single().ShipUnits.ToArray();
            float hull = float.Parse(registry.Fields[unit.Fields["Hull"]].DraftValue(draft), CultureInfo.InvariantCulture);
            HardPointModel[] models = points.Select((point, index) => new HardPointModel(point.HardPointType, index,
                int.Parse(registry.FieldsFor(point).Single(field => field.Stat == "unlockLevel" && !field.SharedMountSource).DraftValue(draft), CultureInfo.InvariantCulture),
                healthWeight: float.Parse(registry.FieldsFor(point).Single(field => field.Stat == "healthWeight" && !field.SharedMountSource).DraftValue(draft), CultureInfo.InvariantCulture))).ToArray();
            float[] values = registry.Resolve<HardPointHealthSettings>().CreateBudget().Calculate(hull * data.HardPointBudgetMultiplier, data.ShipClass, models);
            return points.Select((point, index) => (point, value: values[index])).ToDictionary(entry => entry.point, entry => entry.value);
        }

        public static void Hangar(BalanceRegistration registry, Object data, SerializedProperty entries, string key, BalanceUnit unit)
        {
            int bayIndex = 0;
            foreach (SerializedProperty entry in BalanceRegistration.Elements(entries))
            {
                var squadronType = (SquadronType)entry.FindPropertyRelative("squadronType").intValue;
                string squadronKey = registry.Resolve<UnitCatalog>().GetSquadron(squadronType).Key;
                foreach (string name in new[] { "squadronType", "reserve", "maxActive" })
                    registry.Add(data, key + "/bay/" + bayIndex + "/" + name, entry.propertyPath + "." + name,
                        BalanceFieldGroup.Hangar, unit.Name + " / Bay " + (bayIndex + 1) + " / " + squadronKey,
                        BalanceFieldOwner.UnitData, unit.Kind == BalanceUnitKind.Structure, new[] { unit },
                        name == "squadronType" ? typeof(SquadronType) : null);
                bayIndex++;
            }
        }
    }
}
