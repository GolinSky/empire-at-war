using EmpireAtWar.Battle.Entities;
using UnityEngine;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Vision
{
    /// <summary>Gives the owner's team vision around a structure for as long as it exists.</summary>
    public sealed class StructureVisionSource : IInitializable, ILateDisposable
    {
        private readonly IVisionService _visionService;
        private readonly IVisionData _data;
        private readonly Transform _viewTransform;
        private readonly PlayerId _owner;

        public StructureVisionSource(IVisionService visionService, IVisionData data,
            IEntityTransformFacade entityTransform, PlayerId owner)
        {
            _visionService = visionService;
            _data = data;
            _viewTransform = entityTransform.Transform;
            _owner = owner;
        }

        public void Initialize() => _visionService.Register(_owner, _viewTransform, _data.VisionRange);

        public void LateDispose() => _visionService.Unregister(_viewTransform);
    }
}
