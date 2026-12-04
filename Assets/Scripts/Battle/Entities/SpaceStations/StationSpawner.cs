using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public class StationSpawner : IInitializable, ILateDisposable, IStationSpawner
    {
        private readonly SpaceStationFactory _spaceStationFactory;
        private readonly IMapModelObserver _mapModel;
        private readonly IPlayerRegistry _playerRegistry;
        private readonly PlayerSlot _owner;

        public StationSpawner(
            SpaceStationFactory spaceStationFactory,
            IMapModelObserver mapModel,
            IPlayerRegistry playerRegistry,
            PlayerSlot owner)
        {
            _owner = owner;
            _spaceStationFactory = spaceStationFactory;
            _mapModel = mapModel;
            _playerRegistry = playerRegistry;
        }

        public void Initialize()
        {
            _playerRegistry.RegisterStationSpawner(_owner.Id, this);
        }

        public void LateDispose()
        {
            _playerRegistry.UnregisterStationSpawner(_owner.Id);
        }

        public void Spawn()
        {
            _spaceStationFactory.Create(
                _owner.Id,
                _owner.Faction,
                _mapModel.GetStationPosition(_owner.Id));
        }
    }
}
