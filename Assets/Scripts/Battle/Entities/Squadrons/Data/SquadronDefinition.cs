using UnityEngine;
using UnityEngine.AddressableAssets;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    [CreateAssetMenu(fileName = nameof(SquadronDefinition), menuName = "Data/Units/Squadron Definition")]
    public sealed class SquadronDefinition : UnitDefinition
    {
        [Header("Squadron")]
        [SerializeField] private AssetReferenceT<SquadronData> data;
        [Tooltip("Name in the battle result when no faction fields the squadron; empty = the key with spaces.")]
        [SerializeField] private string retiredName;

        public AssetReferenceT<SquadronData> Data => data;
        public string RetiredName => retiredName;
        public override UnitTypeId TypeId => UnitTypeId.FromSquadronId(Id);
    }
}
