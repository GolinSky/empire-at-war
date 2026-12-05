using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEditor;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.Balance
{
    // Adds and removes a carrier's hangar bays. Bay count is structure, not a draft value: it is written to the
    // ShipData at once (Edit > Undo reverts it), and the inventory is rebuilt so bay fields match the new rows.
    public static class BalanceHangarBays
    {
        private const string BAYS = "hangarBays";

        // Empty when the bay count may change; otherwise why not.
        public static string BlockReason(ShipData data, IEnumerable<BalanceUnit> users, BalanceRegistration registry, BalanceDraft draft)
        {
            bool staged = registry.FieldsFor(data).Any(field => field.Stat.StartsWith(BAYS + "/")
                && draft.Changes.Any(change => change.Key == field.Key));
            if (staged) return "Apply or discard this ship's staged bay values first: bay rows would shift.";
            foreach (Object hangar in users.SelectMany(unit => unit.Components).OfType<HangarComponent>().Distinct())
                using (SerializedObject serialized = new SerializedObject(hangar))
                {
                    int launchPoints = serialized.FindProperty("bayLaunchPoints").arraySize;
                    int hardPoints = serialized.FindProperty("bayHardPoints").arraySize;
                    if (launchPoints + hardPoints != 0)
                        return $"{hangar.name} binds {launchPoints} bay launch points and {hardPoints} bay hardpoints: change the prefab with the bays.";
                }
            return "";
        }

        // The new bay copies the last bay's squadron and numbers.
        public static void Add(ShipData data)
        {
            using (SerializedObject serialized = new SerializedObject(data))
            {
                SerializedProperty bays = serialized.FindProperty(BAYS);
                bays.arraySize++;
                Save(serialized, data);
            }
        }

        public static void Remove(ShipData data, int bay)
        {
            using (SerializedObject serialized = new SerializedObject(data))
            {
                SerializedProperty bays = serialized.FindProperty(BAYS);
                if (bays.arraySize <= 1) throw new System.InvalidOperationException($"{data.name}: a carrier keeps at least one hangar bay.");
                bays.DeleteArrayElementAtIndex(bay);
                Save(serialized, data);
            }
        }

        private static void Save(SerializedObject serialized, ShipData data)
        {
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
        }
    }
}
