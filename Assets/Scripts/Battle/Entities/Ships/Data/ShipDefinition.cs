using UnityEngine;
using UnityEngine.AddressableAssets;

namespace EmpireAtWar.Battle.Entities.Ships
{
    [CreateAssetMenu(fileName = nameof(ShipDefinition), menuName = "Data/Units/Ship Definition")]
    public sealed class ShipDefinition : UnitDefinition
    {
        [Header("Ship")]
        [SerializeField] private AssetReferenceT<ShipData> data;
        [Tooltip("Load the view before the battle runs, for ships whose first spawn takes longer than a frame.")]
        [SerializeField] private bool preloadView;

        public AssetReferenceT<ShipData> Data => data;
        public bool PreloadView => preloadView;
        public override UnitTypeId TypeId => UnitTypeId.FromShipId(Id);
    }
}
