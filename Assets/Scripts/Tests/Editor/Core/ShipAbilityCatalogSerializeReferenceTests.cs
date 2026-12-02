using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Services.ShipAbilities;
using NUnit.Framework;
using UnityEditor;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Tests.Editor
{
    // Rename safety: ShipAbilityDefinition.settings is [SerializeReference], so the asset stores each settings
    // class by assembly, namespace and name. Renaming or moving one without [MovedFrom] drops the entry.
    [Category("Core")]
    public sealed class ShipAbilityCatalogSerializeReferenceTests
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset";

        [Test]
        public void Catalog_HasNoManagedReferenceWithAMissingType()
        {
            ShipAbilityCatalog catalog = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);
            Assert.That(catalog, Is.Not.Null, CATALOG_PATH);

            string[] missing = SerializationUtility.GetManagedReferencesWithMissingTypes(catalog)
                .Select(reference => $"{reference.assemblyName}:{reference.namespaceName}.{reference.className}")
                .ToArray();
            Assert.That(missing, Is.Empty);
        }

        [Test]
        public void EveryCatalogEntry_ResolvesItsSettings()
        {
            ShipAbilityCatalog catalog = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);
            Dictionary<ShipAbilityId, ShipAbilityDefinition> definitions =
                ((DictionaryWrapper<ShipAbilityId, ShipAbilityDefinition>)typeof(ShipAbilityCatalog)
                    .GetField("definitions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog)).Dictionary;
            Assert.That(definitions, Is.Not.Empty);

            foreach (KeyValuePair<ShipAbilityId, ShipAbilityDefinition> pair in definitions)
                Assert.That(pair.Value.Settings, Is.Not.Null, pair.Key.ToString());
        }
    }
}
