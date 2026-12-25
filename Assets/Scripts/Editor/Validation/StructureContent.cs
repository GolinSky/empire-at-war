using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>One structure a faction can own: its data asset and view prefab, null when the load key finds none.</summary>
    public sealed class StructureContent
    {
        public string Name { get; }
        public Data DataAsset { get; }
        public EntityComponentData ComponentData { get; }
        public EntityView View { get; }
        public int HangarBayCount { get; }

        public StructureContent(string name, Data dataAsset, EntityComponentData componentData, EntityView view,
            int hangarBayCount)
        {
            Name = name;
            DataAsset = dataAsset;
            ComponentData = componentData;
            View = view;
            HangarBayCount = hangarBayCount;
        }
    }
}
