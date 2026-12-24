using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Tutorial.Guided;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    // While FactionType and the faction definitions both exist, they must name the same factions.
    [Category("Core")]
    public sealed class FactionCatalogIdentityTests
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";
        private const string TUTORIAL_SCRIPT_PATH = "Assets/Settings/Data/Tutorial/Guided/TutorialScript.asset";
        private const int UNKNOWN_ID = int.MaxValue - 1;
        private const int GAP_ID = 40;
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
        public void DisplayNames_AreUniqueAndNotEmpty()
        {
            Assert.That(_catalog.Factions.Select(definition => definition.DisplayName), Is.Unique);
            Assert.That(_catalog.Factions.Any(definition => string.IsNullOrWhiteSpace(definition.DisplayName)), Is.False);
        }

        [Test]
        public void TutorialOpponents_AreOtherCatalogFactionsWithTutorialUnits()
        {
            TutorialScript script = AssetDatabase.LoadAssetAtPath<TutorialScript>(TUTORIAL_SCRIPT_PATH);
            Assert.That(script.EnemyGroups, Is.Not.Empty);
            foreach (FactionDefinition definition in _catalog.Factions)
            {
                FactionDefinition opponent = definition.TutorialOpponent;

                Assert.That(opponent, Is.Not.SameAs(definition), definition.Key);
                Assert.That(_catalog.Factions, Does.Contain(opponent), definition.Key);
                foreach (TutorialEnemyGroup group in script.EnemyGroups)
                {
                    Assert.That(group.GetUnits(opponent.FactionType).Units, Is.Not.Empty, definition.Key);
                }
            }
        }

        [Test]
        public void TutorialOpponent_MissingOneNamesTheFaction()
        {
            var definition = ScriptableObject.CreateInstance<FactionDefinition>();
            try
            {
                JsonUtility.FromJsonOverwrite("{\"key\":\"" + UNKNOWN_KEY + "\"}", definition);

                Assert.That(() => definition.TutorialOpponent,
                    Throws.InvalidOperationException.With.Message.Contains(UNKNOWN_KEY));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void ListRows_FollowTheCatalogOrder()
        {
            string[] names = _catalog.GetDisplayNames();

            Assert.That(names.Length, Is.EqualTo(_catalog.Factions.Count));
            for (int index = 0; index < names.Length; index++)
            {
                FactionDefinition definition = _catalog.Factions[index];

                Assert.That(names[index], Is.EqualTo(definition.DisplayName), definition.Key);
                Assert.That(_catalog.At(index), Is.SameAs(definition), definition.Key);
                Assert.That(_catalog.IndexOf(definition.FactionType), Is.EqualTo(index), definition.Key);
                Assert.That(_catalog.Contains(definition.FactionType), Is.True, definition.Key);
            }
        }

        [Test]
        public void ListRows_WorkForAnIdThatIsNotTheRowNumber()
        {
            var first = ScriptableObject.CreateInstance<FactionDefinition>();
            var added = ScriptableObject.CreateInstance<FactionDefinition>();
            var catalog = ScriptableObject.CreateInstance<FactionCatalog>();
            try
            {
                JsonUtility.FromJsonOverwrite("{\"factionType\":0,\"displayName\":\"First\"}", first);
                JsonUtility.FromJsonOverwrite("{\"factionType\":" + GAP_ID + ",\"displayName\":\"Added\"}", added);
                var serialized = new SerializedObject(catalog);
                SerializedProperty factions = serialized.FindProperty("factions");
                factions.arraySize = 2;
                factions.GetArrayElementAtIndex(0).objectReferenceValue = first;
                factions.GetArrayElementAtIndex(1).objectReferenceValue = added;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(catalog.GetDisplayNames(), Is.EqualTo(new[] { "First", "Added" }));
                Assert.That(catalog.IndexOf((FactionType)GAP_ID), Is.EqualTo(1));
                Assert.That(catalog.At(1), Is.SameAs(added));
                Assert.That(catalog.Contains((FactionType)GAP_ID), Is.True);
                Assert.That(catalog.Contains((FactionType)1), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(added);
                UnityEngine.Object.DestroyImmediate(first);
            }
        }

        [Test]
        public void EnumLookups_RejectUnknownFactions()
        {
            Assert.That(_catalog.Contains((FactionType)UNKNOWN_ID), Is.False);
            Assert.That(_catalog.Contains((FactionType)(-1)), Is.False);
            Assert.That(() => _catalog.IndexOf((FactionType)UNKNOWN_ID), Throws.TypeOf<KeyNotFoundException>());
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
        public void GetByKey_FindsEveryDefinitionAndNamesAnUnknownKey()
        {
            foreach (FactionDefinition definition in _catalog.Factions)
            {
                Assert.That(_catalog.GetByKey(definition.Key), Is.SameAs(definition), definition.Key);
            }

            Assert.That(() => _catalog.GetByKey(UNKNOWN_KEY),
                Throws.TypeOf<KeyNotFoundException>().With.Message.Contains(UNKNOWN_KEY));
        }

        [Test]
        public void LogKeys_AreTheCatalogKeysAndTheNumberForAnUnknownId()
        {
            foreach (FactionDefinition definition in _catalog.Factions)
            {
                FactionLogKeys.Register(definition.Id, definition.Key);
            }

            foreach (FactionDefinition definition in _catalog.Factions)
            {
                Assert.That(FactionLogKeys.Get(definition.FactionType), Is.SameAs(definition.Key));
            }

            Assert.That(FactionLogKeys.Get((FactionType)UNKNOWN_ID), Is.EqualTo(UNKNOWN_ID.ToString()));
            Assert.That(FactionLogKeys.Get((FactionType)(-1)), Is.EqualTo("-1"));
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
