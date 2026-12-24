using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Economy
{
    // Placement previews are Addressable references, not prefab references, so loading this data does not pull every
    // faction's ship art into its bundle. Keys are Addressables GUIDs for IAssetService.LoadComponent<UnitSpawnView>.
    [CreateAssetMenu(fileName = nameof(ReinforcementData), menuName = "Data/Reinforcement Data")]
    public class ReinforcementData : Data
    {
        [SerializeField] private DictionaryWrapper<ShipType, AssetReferenceGameObject> spawnShipWrapper;
        [SerializeField] private DictionaryWrapper<SquadronType, AssetReferenceGameObject> spawnSquadronWrapper;
        [SerializeField] private DictionaryWrapper<MiningFacilityType, AssetReferenceGameObject> spawnFacilityWrapper;
        [SerializeField] private DictionaryWrapper<DefendPlatformType, AssetReferenceGameObject> defendPlatformWrapper;
        [SerializeField] private DictionaryWrapper<FactionType, AssetReferenceGameObject> secondStationWrapper;

        public string GetSpawnPrefabKey(ShipType shipType)
        {
            return spawnShipWrapper.Dictionary[shipType].AssetGUID;
        }

        public string GetSpawnPrefabKey(MiningFacilityType miningFacilityType)
        {
            if (spawnFacilityWrapper.Dictionary.TryGetValue(miningFacilityType, out AssetReferenceGameObject spawnView))
            {
                return spawnView.AssetGUID;
            }

            return spawnFacilityWrapper.Dictionary.Values.First().AssetGUID;
        }

        public string GetSpawnPrefabKey(SquadronType squadronType)
        {
            return spawnSquadronWrapper.Dictionary[squadronType].AssetGUID;
        }

        public string GetSpawnPrefabKey(DefendPlatformType defendPlatformType)
        {
            if (defendPlatformWrapper.Dictionary.TryGetValue(defendPlatformType, out AssetReferenceGameObject spawnView))
            {
                return spawnView.AssetGUID;
            }

            return defendPlatformWrapper.Dictionary.Values.First().AssetGUID;
        }

        public string GetSecondStationPrefabKey(FactionType faction) =>
            secondStationWrapper.Dictionary[faction].AssetGUID;

        /// <summary>Previews of every structure a player of this faction can place.</summary>
        public IEnumerable<string> GetStructurePreviewKeys(FactionType faction)
        {
            foreach (AssetReferenceGameObject preview in spawnFacilityWrapper.Dictionary.Values)
                yield return preview.AssetGUID;
            foreach (AssetReferenceGameObject preview in defendPlatformWrapper.Dictionary.Values)
                yield return preview.AssetGUID;
            yield return GetSecondStationPrefabKey(faction);
        }
    }
}
