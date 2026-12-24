using UnityEngine;
using UnityEngine.AddressableAssets;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    [CreateAssetMenu(fileName = nameof(SquadronDefinition), menuName = "Data/Units/Squadron Definition")]
    public sealed class SquadronDefinition : UnitDefinition
    {
        [Header("Squadron")]
        [SerializeField] private AssetReferenceT<SquadronData> data;

        public AssetReferenceT<SquadronData> Data => data;
        public override UnitTypeId TypeId => UnitTypeId.FromSquadronId(Id);
    }
}
