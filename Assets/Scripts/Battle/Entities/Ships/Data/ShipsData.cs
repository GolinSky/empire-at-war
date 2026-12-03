using System;
using UnityEngine;
using UnityEngine.AddressableAssets;
using EmpireAtWar.Battle.Entities;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Entities.Ships
{
    [CreateAssetMenu(fileName = "ShipsData", menuName = "Data/ShipsData")]
    public class ShipsData : EmpireAtWar.Core.Data
    {
        [SerializeField] private DictionaryWrapper<ShipType, AssetReferenceT<ShipData>> shipsData;

        public string GetShipDataPath(ShipType shipType)
        {
            return shipsData.Dictionary[shipType].AssetGUID;
        }
    }
}