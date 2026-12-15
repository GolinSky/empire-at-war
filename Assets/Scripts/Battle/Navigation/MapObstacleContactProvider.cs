using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Navigation
{
    public sealed class MapObstacleContactProvider : IMapObstacleContactProvider, IInitializable, ILateDisposable, IObserver<BattleMap>
    {
        private readonly INotifier<BattleMap> _battleMap;
        private readonly IStationRegistry _stations;
        private readonly MapGenerationSettings _settings;
        private readonly List<MapObstacle> _sources = new List<MapObstacle>();
        private IReadOnlyList<StationObstacle> _stationObstacles = Array.Empty<StationObstacle>();

        public MapObstacleContactProvider(INotifier<BattleMap> battleMap, IStationRegistry stations,
            MapGenerationSettings settings)
        {
            _battleMap = battleMap;
            _stations = stations;
            _settings = settings;
        }

        // The planet surface ceiling: no hull goes below it.
        public float FloorHeight => _settings.PlanetSurfaceCeiling;

        public void Initialize()
        {
            _battleMap.AddObserver(this);
        }

        public void LateDispose()
        {
            _battleMap.RemoveObserver(this);
        }

        public void UpdateState(BattleMap battleMap)
        {
            _sources.Clear();
            _sources.AddRange(battleMap.Obstacles);
            _stationObstacles = battleMap.StationObstacles;
        }

        public void CopyContacts(List<ObstacleContact> destination)
        {

            destination.Clear();
            for (int i = 0; i < _sources.Count; i++)
            {
                MapObstacle source = _sources[i];
                if (source == null)
                {
                    throw new InvalidOperationException(
                        "A registered map obstacle contact source is missing.");
                }

                destination.Add(source.Contact);
            }

            foreach (StationObstacle obstacle in _stationObstacles)
            {
                if (!_stations.TryGetLivingStation(obstacle.Owner, out var station)) continue;
                // The map slot belongs to the main station, not a surviving second station elsewhere.
                if (station.TryGetFacade(out ISecondStationFacade _)) continue;
                IStationHullFacade hull = station.GetFacade<IStationHullFacade>();
                destination.Add(obstacle.GetContact(hull.GetHullRadius(obstacle.Position), hull.HullBottom,
                    hull.HullTop));
            }
        }
    }
}
