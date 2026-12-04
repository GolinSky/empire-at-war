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
    }
}
