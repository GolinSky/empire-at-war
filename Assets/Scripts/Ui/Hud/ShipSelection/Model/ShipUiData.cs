using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;
using UnityEngine;
using UnityEngine.Serialization;

namespace EmpireAtWar.Ui.Hud.ShipSelection
{
    [CreateAssetMenu(fileName = nameof(ShipUiData), menuName = "Data/ShipUiData")]
    public class ShipUiData : Data, IShipIconProvider
    {
        [FormerlySerializedAs("shipUiWrapper")] [SerializeField] private DictionaryWrapper<ShipType, Sprite> shipIconWrapper;
        [SerializeField] private DictionaryWrapper<SquadronType, Sprite> squadronIconWrapper;

        public Sprite GetShipIcon(ShipType shipType)
        {
            return shipIconWrapper.Dictionary[shipType];
        }

        public Sprite GetSquadronIcon(SquadronType squadronType)
        {
            return squadronIconWrapper.Dictionary[squadronType];
        }
    }
}
