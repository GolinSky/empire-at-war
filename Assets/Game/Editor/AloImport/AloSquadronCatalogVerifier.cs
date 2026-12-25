using System;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor;
using EmpireAtWar.Platform.Assets;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace EmpireAtWar.Game.Editor.AloImport
{
    public static class AloSquadronCatalogVerifier
    {
        public static string Resolve(JToken hangar)
        {
            int key = (int)hangar["squadronKey"];
            if (!EditorUnitCatalog.Load().TryGetSquadron(key, out SquadronDefinition squadron)) throw new InvalidOperationException("Unknown squadron key " + key);
            string catalogGuid = (string)hangar["squadronGuid"];
            var catalog = AssetDatabase.LoadAssetAtPath<AssetMappingData>(AssetDatabase.GUIDToAssetPath(catalogGuid));
            if (catalog == null) throw new InvalidOperationException("Hangar squadronGuid must identify the shared AssetMappingData catalog.");
            // The mapping catalog names squadron data by unit key plus SquadronData.
            string address = squadron.Key + nameof(SquadronData);
            SerializedProperty entries = new SerializedObject(catalog).FindProperty("assetMappings.keyValue");
            if (entries == null) throw new InvalidOperationException("AssetMappingData has no serialized assetMappings catalog.");
            string dataGuid = null;
            int matches = 0;
            for (int index = 0; index < entries.arraySize; index++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(index);
                if (entry.FindPropertyRelative("key").stringValue != address) continue;
                matches++;
                dataGuid = entry.FindPropertyRelative("value.m_AssetGUID").stringValue;
            }
            if (matches != 1 || string.IsNullOrEmpty(dataGuid)) throw new InvalidOperationException("Hangar runtime key must resolve exactly once: " + address);
            if (AssetDatabase.LoadAssetAtPath<SquadronData>(AssetDatabase.GUIDToAssetPath(dataGuid)) == null)
                throw new InvalidOperationException("Hangar runtime key does not resolve saved SquadronData: " + address);
            return dataGuid;
        }
    }
}
