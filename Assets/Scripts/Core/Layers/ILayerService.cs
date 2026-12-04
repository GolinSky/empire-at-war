using UnityEngine;

namespace EmpireAtWar.Core
{
    public interface ILayerService
    {
        LayerMask CoreGameCameraMask { get; }

        LayerMask CinemaCameraMask { get; }

        int GetLayer(LayerKey key);

        LayerMask GetMask(params LayerKey[] keys);

        bool IsInLayer(GameObject gameObject, LayerKey key);

        /// <summary>Children on render-only layers (WorldUi, Fog) keep their layer.</summary>
        void Apply(GameObject gameObject, LayerKey key, bool includeChildren);
    }
}
