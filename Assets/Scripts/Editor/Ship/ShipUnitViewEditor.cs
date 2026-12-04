using System.Linq;
using EmpireAtWar.Battle.Entities;
using UnityEditor;
using UnityEngine;
using EmpireAtWar.Battle.Health;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Editor.Ship
{
    [EditorToolInfo("Select a ship-view root GameObject first. Assigns sequential hardpoint IDs using the existing setup command; save the edited scene or prefab afterwards.")]
    public static class ShipUnitViewEditor
    {
        [MenuItem("Tools/Empire At War/Units/Ships/Set Up Ship Hardpoint IDs")]
        public static void SetUpShipUnits()
        {
            GameObject selectionObject = (GameObject)Selection.objects.FirstOrDefault();

            if (!selectionObject.name.Contains(ShipAssets.VIEW_SUFFIX))
            {
                Debug.LogError("This is not ship view root object");
                return;
            }
            
            IHardPointProvider[] shipUnits = selectionObject.GetComponentsInChildren<IHardPointProvider>();

            int counter = 0;
            foreach (IHardPointProvider unitProvider in shipUnits)
            {
                unitProvider.SetId(counter);
                counter++;
                EditorUtility.SetDirty(unitProvider.GameObject);
            }
            EditorUtility.SetDirty(selectionObject);
            
        }
        
    }
}
