using System;
using System.Linq;
using EmpireAtWar.Editor.Balance;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Balance")]
    public sealed class BalanceDraftUsageTests
    {
        [Test]
        public void WeaponDraft_UpdatesConsumersAndCompareFieldsThenUndoRestoresThem()
        {
            BalanceRegistration registry = BalanceInventory.Build();
            Assert.That(registry.Errors, Is.Empty);
            BalanceUnit unit = registry.Units.First(entry => entry.Id == "Separatist/ships/101");
            var mounts = registry.Fields.Values.Where(field => !field.SharedMountSource && field.Stat == "WeaponType" && field.Users.Contains(unit)).ToList();
            string oldId = mounts[0].Read();
            BalanceField oldProfile = registry.Fields.Values.Single(field => field.Stat == "weapon/" + oldId + "/" + BalanceWeaponAdapter.DEFINITION_MARKER);
            BalanceField newProfile = registry.Fields.Values.First(field => field.Stat.StartsWith("weapon/") && field.Stat.EndsWith("/" + BalanceWeaponAdapter.DEFINITION_MARKER) && !field.Users.Contains(unit));
            string schema = newProfile.Schema;
            BalanceDraft draft = new BalanceDraft();
            var replaced = mounts.Where(field => field.Read() == oldId).ToList();
            draft.SetMany(replaced.Select(field => field.Snapshot()).ToList(), replaced.Select(_ => newProfile.Stat.Split('/')[1]).ToList());
            BalanceDraftUsage usage = new BalanceDraftUsage(registry, draft);
            Assert.That(usage.Users(oldProfile).Contains(unit), Is.False);
            Assert.That(usage.Users(newProfile).Contains(unit), Is.True);
            Assert.That(usage.Fields(unit).ContainsKey(oldProfile.Stat), Is.False);
            Assert.That(usage.Fields(unit)[newProfile.Stat], Is.EqualTo(newProfile.Key));
            Assert.That(newProfile.Schema, Is.EqualTo(schema), "Preview must not replace the live conflict baseline.");
            Assert.That(replaced.All(field => field.Read() == oldId), Is.True);
            draft.Undo();
            usage = new BalanceDraftUsage(registry, draft);
            Assert.That(usage.Users(oldProfile).Contains(unit), Is.True);
            Assert.That(usage.Users(newProfile).Contains(unit), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AbilityDraft_UpdatesSharedSettingsAndDefinitionConsumers(bool aliased)
        {
            BalanceRegistration registry = BalanceInventory.Build();
            Assert.That(registry.Errors, Is.Empty);
            BalanceField settings = registry.Fields.Values.First(field => field.Stat.StartsWith("settings/3/"));
            // The shield merge removed the catalog's last alias; model one in this registry only.
            if (aliased) settings.Stat = settings.Stat.Replace("settings/3/", "settings/3+5/");
            string id = aliased ? "5" : "3";
            BalanceField definition = registry.Fields.Values.Single(field => field.Stat == "ability/" + id + "/duration");
            BalanceUnit unit = registry.Units.First(entry => entry.Kind == BalanceUnitKind.Ship && !settings.Users.Contains(entry));
            BalanceField assignment = registry.Fields[unit.Fields["Abilities"]];
            string before = assignment.Read();
            BalanceDraft draft = new BalanceDraft(); draft.Set(assignment.Snapshot(), id);
            BalanceDraftUsage usage = new BalanceDraftUsage(registry, draft);
            Assert.That(usage.Users(settings).Contains(unit), Is.True);
            Assert.That(usage.Users(definition).Contains(unit), Is.True);
            Assert.That(usage.Fields(unit)[settings.Stat], Is.EqualTo(settings.Key));
            Assert.That(assignment.Read(), Is.EqualTo(before));
            draft.Set(assignment.Snapshot(), "");
            usage = new BalanceDraftUsage(registry, draft);
            Assert.That(usage.Users(settings).Contains(unit), Is.False);
            Assert.That(usage.Fields(unit).ContainsKey(settings.Stat), Is.False);
        }

        [Test]
        public void ShieldRegenTierDraft_MovesUnitToNewTierValueThenUndoRestoresIt()
        {
            BalanceRegistration registry = BalanceInventory.Build();
            Assert.That(registry.Errors, Is.Empty);
            BalanceUnit unit = registry.Units.First(entry => entry.Fields.ContainsKey("ShieldRegenTier"));
            BalanceField tier = registry.Fields[unit.Fields["ShieldRegenTier"]];
            string savedId = tier.Read();
            string nextId = Enum.GetValues(tier.EnumType).Cast<Enum>().Select(id => Convert.ToInt32(id).ToString()).First(id => id != savedId);
            BalanceField oldValue = registry.Fields[unit.Fields[BalanceUnitAdapter.SHIELD_REGEN_TIER_VALUE + savedId]];
            BalanceField newValue = registry.Fields[unit.Fields[BalanceUnitAdapter.SHIELD_REGEN_TIER_VALUE + nextId]];
            Assert.That(oldValue.Users.Contains(unit), Is.True);
            Assert.That(newValue.Users.Contains(unit), Is.False);
            string schema = newValue.Schema;
            BalanceDraft draft = new BalanceDraft(); draft.Set(tier.Snapshot(), nextId);
            BalanceDraftUsage usage = new BalanceDraftUsage(registry, draft);
            Assert.That(usage.Users(oldValue).Contains(unit), Is.False);
            Assert.That(usage.Users(newValue).Contains(unit), Is.True);
            Assert.That(usage.Fields(unit).ContainsKey(oldValue.Stat), Is.False);
            Assert.That(usage.Fields(unit)[newValue.Stat], Is.EqualTo(newValue.Key));
            Assert.That(newValue.Schema, Is.EqualTo(schema), "Preview must not replace the live conflict baseline.");
            Assert.That(tier.Read(), Is.EqualTo(savedId));
            draft.Undo();
            usage = new BalanceDraftUsage(registry, draft);
            Assert.That(usage.Users(oldValue).Contains(unit), Is.True);
            Assert.That(usage.Users(newValue).Contains(unit), Is.False);
        }

        [TestCase(16)]
        [TestCase(17)]
        [TestCase(18)]
        public void MissingWeaponProfile_ShowsErrorAndOffersOnlyRegisteredChoices(int id)
        {
            BalanceRegistration registry = BalanceInventory.Build();
            Assert.That(registry.Errors, Is.Empty);
            BalanceUnit unit = registry.Units.First(entry => entry.Kind == BalanceUnitKind.Ship);
            BalanceField mount = registry.Fields.Values.First(field => !field.SharedMountSource && field.Stat == "WeaponType" && field.Users.Contains(unit));
            BalanceWindowState state = new BalanceWindowState(); state.Draft.Set(mount.Snapshot(), id.ToString());
            BalanceDraftUsage usage = new BalanceDraftUsage(registry, state.Draft);
            BalanceDpsEstimate estimate = new BalanceDpsEstimator(registry).Estimate(unit, state.Draft);
            Assert.That(estimate.HasValue, Is.False);
            Assert.That(estimate.Problem, Does.Contain("Missing weapon profile"));
            VisualElement card = BalanceFieldView.Create(mount, state.Draft, usage, _ => { }, () => { });
            Assert.That(card.Q<HelpBox>().text, Does.Contain("Missing weapon profile"));
            Assert.That(card.Q<DropdownField>().choices, Does.Not.Contain(BalanceFieldView.Display(mount, id.ToString())));
            Assert.That(card.Q<DropdownField>().choices.Count, Is.EqualTo(usage.WeaponIds.Count));
            Assert.That(BalanceValidation.Preflight(registry, state.Draft), Has.Some.Contains("Weapon profile missing"));
        }
    }
}
