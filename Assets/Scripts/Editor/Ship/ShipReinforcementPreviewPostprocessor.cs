using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Editor
{
    /// <summary>Refits a ship's reinforcement preview whenever its ship view prefab is saved.</summary>
    public sealed class ShipReinforcementPreviewPostprocessor : AssetPostprocessor
    {
        private const string PREFAB_EXTENSION = ".prefab";

        private static void OnPostprocessAllAssets(
            string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            List<string> changed = new List<string>();
            foreach (string path in importedAssets)
            {
                if (!path.EndsWith(EditorUnitCatalog.SHIP_VIEW_SUFFIX + PREFAB_EXTENSION, StringComparison.Ordinal))
                    continue;

                string name = Path.GetFileNameWithoutExtension(path);
                changed.Add(name.Substring(0, name.Length - EditorUnitCatalog.SHIP_VIEW_SUFFIX.Length));
            }

            if (changed.Count == 0) return;

            // Saving another prefab during this import callback would nest imports.
            EditorApplication.delayCall += () =>
            {
                UnitCatalog units = EditorUnitCatalog.Load();
                foreach (string shipKey in changed)
                {
                    if (!units.TryGetByKey(shipKey, out UnitDefinition unit) || !unit.TypeId.IsShip)
                        continue;

                    ShipType shipType = unit.TypeId.ShipType;
                    string result = ShipReinforcementPreviewSync.Sync(shipType, ShipReinforcementPreviewSync.LoadShipView(shipType));
                    if (result != ShipReinforcementPreviewSync.IN_SYNC)
                        UnityEngine.Debug.Log($"{shipKey} reinforcement preview refit to its ship view: {result}");
                }
            };
        }
    }
}
