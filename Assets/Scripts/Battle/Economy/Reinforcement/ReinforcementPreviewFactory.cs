using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Battle.Economy
{
    public sealed class ReinforcementPreviewFactory
    {
        private readonly ISpawnFacing _stationFacingService;

        private readonly PlayerSlot _owner;

        public ReinforcementPreviewFactory(ISpawnFacing stationFacingService, PlayerSlot owner)
        {
            _stationFacingService = stationFacingService;
            _owner = owner;
        }

        public UnitSpawnView Create(UnitSpawnView prefab) =>
            Create(prefab, _stationFacingService.GetRotation(_owner.Id));

        public UnitSpawnView Create(UnitSpawnView prefab, Quaternion rotation)
        {
            UnitSpawnView preview = Object.Instantiate(prefab);
            preview.UpdatePosition(preview.Position);
            preview.SetRotation(rotation);
            return preview;
        }

        /// <summary>The automatic preview heading: the shared landing rule (<see cref="ISpawnFacing.GetLandingFacing"/>).</summary>
        public Quaternion GetLandingFacing(Vector3 position) => _stationFacingService.GetLandingFacing(_owner.Id, position);
    }
}
