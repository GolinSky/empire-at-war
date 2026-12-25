using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Saves;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Abilities")]
    public sealed class ShieldAbilityMigrationTests
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset";

        [TestCase(13, TestAbilities.BOOST_SHIELD_POWER)]
        [TestCase(15, TestAbilities.BOOST_SHIELD_POWER)]
        [TestCase(17, TestAbilities.BOOST_SHIELD_POWER)]
        [TestCase(26, TestAbilities.BOOST_SHIELD_POWER)]
        [TestCase(34, TestAbilities.BOOST_SHIELD_POWER)]
        [TestCase(45, TestAbilities.BOOST_SHIELD_POWER)]
        [TestCase(53, TestAbilities.BOOST_SHIELD_POWER)]
        [TestCase(14, TestAbilities.BOOST_ENGINE_POWER)]
        [TestCase(21, TestAbilities.BOOST_ENGINE_POWER)]
        [TestCase(37, TestAbilities.BOOST_ENGINE_POWER)]
        [TestCase(12, TestAbilities.BOOST_WEAPON_POWER)]
        [TestCase(20, TestAbilities.BOOST_WEAPON_POWER)]
        [TestCase(23, TestAbilities.BOOST_WEAPON_POWER)]
        [TestCase(31, TestAbilities.BOOST_WEAPON_POWER)]
        [TestCase(32, TestAbilities.BOOST_WEAPON_POWER)]
        [TestCase(38, TestAbilities.BOOST_WEAPON_POWER)]
        public void LegacySave_ValidatesAndRestoresSharedAbilityWithoutShorteningCooldown(int legacyId, ShipAbilityId currentId)
        {
            AbilitySlotSave save = Migrate(new[] { JsonUtility.FromJson<AbilitySlotSave>(
                $"{{\"id\":{legacyId},\"state\":2,\"timeLeft\":83.5}}") })[0];
            Assert.That(save.Id, Is.EqualTo(currentId));
            Assert.DoesNotThrow(() => Validate(new[] { save }, new[] { currentId }));

            ShipAbilityDefinition definition = Catalog().Get(save.Id);
            var slot = new ShipAbilitySlot(null, definition, save.Id);
            new ShipAbilityService(null, null, new VisionService(null, false, () => 0f)).Restore(slot, save.State, save.TimeLeft);

            Assert.That(slot.State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(slot.TimeLeft, Is.EqualTo(83.5f));
            Assert.That(slot.Progress01, Is.EqualTo(1f));
            Assert.That(AbilitySlotSave.From(slot).Id, Is.EqualTo(currentId));
            Assert.That(JsonUtility.ToJson(AbilitySlotSave.From(slot)), Does.Contain($"\"id\":{(int)currentId},"));
        }

        [Test]
        public void LegacySave_PreservesSlotOrderAndUnrelatedIds()
        {
            AbilitySlotSave[] slots = Migrate(new[]
            {
                JsonUtility.FromJson<AbilitySlotSave>("{\"id\":7,\"state\":0,\"timeLeft\":0}"),
                JsonUtility.FromJson<AbilitySlotSave>("{\"id\":17,\"state\":0,\"timeLeft\":0}")
            });
            Assert.DoesNotThrow(() => Validate(slots,
                new[] { TestAbilities.CONCENTRATE_FIRE, TestAbilities.BOOST_SHIELD_POWER }));
            Assert.That(slots.Length, Is.EqualTo(2));
            Assert.That(slots[0].Id, Is.EqualTo(TestAbilities.CONCENTRATE_FIRE));
            Assert.That(slots[1].State, Is.EqualTo(ShipAbilityState.Ready));
        }

        [Test]
        public void LegacySave_CollidingShieldSlotsAreRejectedRatherThanDiscarded()
        {
            AbilitySlotSave[] slots =
            {
                JsonUtility.FromJson<AbilitySlotSave>("{\"id\":13,\"state\":2,\"timeLeft\":60}"),
                JsonUtility.FromJson<AbilitySlotSave>("{\"id\":26,\"state\":2,\"timeLeft\":90}")
            };
            var error = Assert.Throws<InvalidDataException>(() => Migrate(slots));
            Assert.That(error.Message, Does.Contain("multiple shield power slots"));
            Assert.That(slots.Length, Is.EqualTo(2));
            Assert.That(slots[1].TimeLeft, Is.EqualTo(90f));
        }

        [TestCase("Rebellion/NebulonB", 0)]
        [TestCase("Rebellion/MonCalCruiser", 0)]
        [TestCase("Rebellion/MC80bRemonda", 0)]
        [TestCase("Rebellion/HomeOne", 1)]
        [TestCase("Rebellion/MC80Independence", 0)]
        [TestCase("Separatist/Wavecrest", 0)]
        public void MigratedShip_UsesSharedShieldInOriginalSlot(string ship, int slot)
        {
            ShipData data = AssetDatabase.LoadAssetAtPath<ShipData>(
                "Assets/Settings/Data/Ship/" + ship + "ShipData.asset");
            Assert.That(data.Abilities[slot], Is.EqualTo(TestAbilities.BOOST_SHIELD_POWER));
        }

        [Test]
        public void Catalog_ContainsOnlySharedShieldDefinition()
        {
            ShipAbilityCatalog catalog = Catalog();
            ShipAbilityDefinition shared = catalog.Get(TestAbilities.BOOST_SHIELD_POWER);
            Assert.That(shared.Settings, Is.TypeOf<BoostShieldPowerSettings>());
            Assert.That(shared.CanCancel, Is.True);
            using var serialized = new SerializedObject(catalog);
            SerializedProperty entries = serialized.FindProperty("definitions.keyValue");
            var seen = new HashSet<int>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                int id = entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue;
                Assert.That(Catalog().Abilities.Any(row => (int)row.Id == id), Is.True, $"Obsolete catalog id {id}");
                Assert.That(seen.Add(id), Is.True, $"Duplicate catalog id {id}");
                if (catalog.Get((ShipAbilityId)id).Settings is BoostShieldPowerSettings)
                {
                    Assert.That(id, Is.EqualTo(3));
                    SerializedProperty modifier = entries.GetArrayElementAtIndex(i)
                        .FindPropertyRelative("value.settings.statModifier");
                    // Boosting shields trades offense and speed for regeneration.
                    Assert.That(modifier.FindPropertyRelative("shieldRegenMultiplier").floatValue, Is.GreaterThan(1f));
                    Assert.That(modifier.FindPropertyRelative("damageMultiplier").floatValue, Is.InRange(0f, 1f));
                    Assert.That(modifier.FindPropertyRelative("speedMultiplier").floatValue, Is.InRange(0f, 1f));
                }
            }
        }

        [Test]
        public void Audio_ContainsUniqueCurrentAbilityIds()
        {
            ShipSfxData data = AssetDatabase.LoadAssetAtPath<ShipSfxData>(
                "Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
            using var serialized = new SerializedObject(data);
            SerializedProperty entries = serialized.FindProperty("abilities");
            var seen = new HashSet<int>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                int id = entries.GetArrayElementAtIndex(i).FindPropertyRelative("abilityId").intValue;
                Assert.That(Catalog().Abilities.Any(row => (int)row.Id == id), Is.True, $"Obsolete audio id {id}");
                Assert.That(seen.Add(id), Is.True, $"Duplicate audio id {id}");
            }
            Assert.That(seen, Does.Contain(3));
        }

        private static ShipAbilityCatalog Catalog() => AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);

        private static void Validate(AbilitySlotSave[] slots, IReadOnlyList<ShipAbilityId> expected) =>
            typeof(BattleSaveValidator).GetMethod("ValidateAbilities", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(new BattleSaveValidator(null, null), new object[] { slots, expected, 42L });

        // A ship without slot rules of its own, so only the retired ids change.
        private static AbilitySlotSave[] Migrate(AbilitySlotSave[] slots) =>
            TestSaveMigrations.Load().MigrateAbilities(UnitTypeId.Ship(TestUnits.ISDII), slots);
    }
}
