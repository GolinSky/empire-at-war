using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Core;
using EmpireAtWar.Services.Cheats;
using UnityEngine;

namespace EmpireAtWar.Utils
{
    // Creates debug range rings sharing one serialized line material.
    public sealed class DebugRangeCircleFactory
    {
        private readonly IRangeDebugObserver _rangeDebug;

        private readonly Material _lineMaterial;

        private readonly int _layer;

        public DebugRangeCircleFactory(IRangeDebugObserver rangeDebug, Material lineMaterial, ILayerService layerService)
        {
            _lineMaterial = lineMaterial;
            _rangeDebug = rangeDebug;
            _layer = layerService.GetLayer(LayerKey.WorldUi);
        }

        public DebugRangeCircle Create(string name, Color color, ISelectionModelObserver selection)
        {
            return new DebugRangeCircle(name: name, color: color, lineMaterial: _lineMaterial, rangeDebug: _rangeDebug,
                selection: selection, layer: _layer);
        }

        /// <summary>A world-space looped line on the same material and layer, for drawers that place every point.</summary>
        public LineRenderer CreateRing(string name, Transform parent)
        {
            var ring = new GameObject(name) { layer = _layer };
            ring.transform.SetParent(parent, false);
            LineRenderer line = ring.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.sharedMaterial = _lineMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }
    }
}
