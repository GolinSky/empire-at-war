using EmpireAtWar.Core;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>
    /// Identity of one ship or squadron kind and the assets it loads. The view and preview are Addressable references,
    /// so loading a definition does not pull the unit's art.
    /// </summary>
    public abstract class UnitDefinition : Data
    {
        [Tooltip("Saved and sent over the network: never change it or give it to another unit. Unique per category; 0 is a real unit.")]
        [SerializeField] private int id;
        [Tooltip("Text id, unique over ships and squadrons.")]
        [SerializeField] private string key;
        [SerializeField] private Sprite icon;
        [SerializeField] private AssetReferenceGameObject view;
        [SerializeField] private AssetReferenceGameObject reinforcementPreview;

        public int Id => id;
        public string Key => key;
        public Sprite Icon => icon;
        public AssetReferenceGameObject View => view;
        public AssetReferenceGameObject ReinforcementPreview => reinforcementPreview;
        public abstract UnitTypeId TypeId { get; }
    }
}
