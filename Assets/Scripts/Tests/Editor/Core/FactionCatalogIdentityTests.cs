using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    // While FactionType and the faction definitions both exist, they must name the same factions.
    [Category("Core")]
    public sealed class FactionCatalogIdentityTests
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";
        private const int UNKNOWN_ID = int.MaxValue - 1;
        private const string UNKNOWN_KEY = "NoSuchFaction";

        private FactionCatalog _catalog;

        [OneTimeSetUp]
        public void LoadCatalog()
        {
            _catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(CATALOG_PATH);
            Assert.That(_catalog, Is.Not.Null, CATALOG_PATH);
        }

        [Test]
        public void Catalog_HasExactlyOneDefinitionPerEnumMember()
        {
            string[] expected = Enum.GetValues(typeof(FactionType)).Cast<FactionType>()
                .Select(member => $"{(int)member} {member}").ToArray();
            string[] actual = _catalog.Factions
                .Select(definition => $"{definition.Id.Value} {definition.Key}").ToArray();

            Assert.That(actual, Is.EquivalentTo(expected));
        }

        [Test]
        public void IdsAndKeys_AreUniqueAndKeysAreNotEmpty()
        {
            Assert.That(_catalog.Factions.Select(definition => definition.Id), Is.Unique);
            Assert.That(_catalog.Factions.Select(definition => definition.Key), Is.Unique);
            Assert.That(_catalog.Factions.Any(definition => string.IsNullOrWhiteSpace(definition.Key)), Is.False);
        }

        [Test]
        public void DisplayNames_MatchTheEnumDisplayNames()
        {
            foreach (FactionType member in Enum.GetValues(typeof(FactionType)))
            {
                string displayName = _catalog.Get(member).DisplayName;

                Assert.That(displayName, Is.Not.Null.And.Not.Empty, member.ToString());
                Assert.That(displayName, Is.EqualTo(member.GetDisplayName()), member.ToString());
            }
        }

        [Test]
        public void Lookups_FindEveryDefinition()
        {
            foreach (FactionDefinition definition in _catalog.Factions)
            {
                Assert.That(_catalog.TryGet(definition.Id, out FactionDefinition byId), Is.True, definition.Key);
                Assert.That(byId, Is.SameAs(definition), definition.Key);
                Assert.That(_catalog.Get(definition.Id), Is.SameAs(definition), definition.Key);
                Assert.That(_catalog.TryGetByKey(definition.Key, out FactionDefinition byKey), Is.True, definition.Key);
                Assert.That(byKey, Is.SameAs(definition), definition.Key);
            }
        }

        [Test]
        public void Lookups_RejectUnknownFactions()
        {
            FactionId unknownId = FactionId.FromInt(UNKNOWN_ID);

            Assert.That(_catalog.TryGet(unknownId, out _), Is.False);
            Assert.That(_catalog.TryGet(FactionId.None, out _), Is.False);
            Assert.That(_catalog.TryGetByKey(UNKNOWN_KEY, out _), Is.False);
            Assert.That(() => _catalog.Get(unknownId),
                Throws.TypeOf<KeyNotFoundException>().With.Message.Contains(unknownId.ToString()));
            Assert.That(() => _catalog.Get(FactionId.None),
                Throws.TypeOf<KeyNotFoundException>().With.Message.Contains(FactionId.None.ToString()));
        }

        [Test]
        public void FactionId_DefaultIsNoneAndHasNoValue()
        {
            FactionId id = default;

            Assert.That(id.IsNone, Is.True);
            Assert.That(id == FactionId.None, Is.True);
            Assert.That(id.ToString(), Is.EqualTo("None"));
            Assert.That(() => id.Value, Throws.InvalidOperationException);
        }

        [Test]
        public void FactionId_ZeroIsARealFaction()
        {
            FactionId id = FactionId.FromInt(0);

            Assert.That(id.IsNone, Is.False);
            Assert.That(id.Value, Is.Zero);
            Assert.That(id != FactionId.None, Is.True);
        }

        [Test]
        public void FactionId_EqualityFollowsTheValue()
        {
            FactionId id = FactionId.FromInt(3);
            FactionId same = FactionId.FromInt(3);
            FactionId other = FactionId.FromInt(4);

            Assert.That(id == same, Is.True);
            Assert.That(id.Equals((object)same), Is.True);
            Assert.That(id.GetHashCode(), Is.EqualTo(same.GetHashCode()));
            Assert.That(id != other, Is.True);
            Assert.That(id.Equals(other), Is.False);
            Assert.That(id.ToString(), Is.EqualTo("Faction:3"));
        }

        [Test]
        public void FactionId_RejectsNegativeIds()
        {
            Assert.That(() => FactionId.FromInt(-1), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }
}
