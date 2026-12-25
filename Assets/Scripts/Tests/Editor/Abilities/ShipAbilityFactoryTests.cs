using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Abilities")]
    public sealed class ShipAbilityFactoryTests
    {
        private static readonly HashSet<Type> _statModifierSettings = new HashSet<Type>
        {
            typeof(BoostEnginePowerSettings),
            typeof(BoostShieldPowerSettings),
            typeof(InvulnerabilitySettings)
        };

        [Test]
        public void EverySettingsType_CreatesANewAbilityEachTime()
        {
            ShipAbilityDependencies dependencies = new ShipAbilityDependencies(
                new EntityLocator(), TestPlayers.CreateDuel(), new ImpactEffects(null, null, null),
                AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset"),
                null, new VisionService(TestPlayers.CreateDuel(), false, () => 0f),
                new OfflineSession(TestPlayers.Human), new BattleAreaService(TestPlayers.CreateDuel()),
                new GravityWellEffects(TestPlayers.CreateDuel(), new OfflineSession(TestPlayers.Human), null), null,
                new AbilityEffectPool());
            IShipAbilityFactory factory = new ShipAbilityFactory(dependencies);
            // Shipped settings, not empty ones: a beam's weapon id is data and has no valid default.
            ShipAbilityCatalog catalog = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(
                "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset");
            HashSet<Type> covered = new HashSet<Type>();

            foreach (ShipAbilityId id in Enum.GetValues(typeof(ShipAbilityId)))
            {
                if (id == ShipAbilityId.None) continue;
                ShipAbilityDefinition definition = catalog.Get(id);
                Type settingsType = definition.Settings.GetType();
                covered.Add(settingsType);
                IShipAbility first = factory.Create(definition);
                IShipAbility second = factory.Create(definition);
                Type abilityType = _statModifierSettings.Contains(settingsType)
                    ? typeof(StatModifierAbility)
                    : settingsType.Assembly.GetType(settingsType.FullName.Replace("Settings", "Ability"));
                Assert.That(first, Is.TypeOf(abilityType), id.ToString());
                Assert.That(second, Is.TypeOf(abilityType), id.ToString());
                Assert.That(second, Is.Not.SameAs(first), id.ToString());
            }

            // Other fixtures declare fake settings in this test assembly.
            Assert.That(covered, Is.EquivalentTo(TypeCache.GetTypesDerivedFrom<ShipAbilitySettings>()
                .Where(type => !type.IsAbstract && type.Assembly != GetType().Assembly)));
        }
    }
}
