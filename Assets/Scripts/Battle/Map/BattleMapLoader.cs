using System.Collections.Generic;
using System.Linq;
using System.Threading;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Generates the layout on a worker thread, builds it frame-sliced and publishes the result.</summary>
    public sealed class BattleMapLoader : IBattleMapLoader, INotifier<BattleMap>
    {
        private readonly MapGenerationSettings _settings;
        private readonly BattleMapBuilder _mapLayoutView;
        private readonly BattleSession _gameData;
        private readonly MapModel _mapModel;
        private readonly BattleDefinition _battle;
        private readonly IShipSpawnClearance _spawnClearance;
        private readonly List<IObserver<BattleMap>> _observers = new List<IObserver<BattleMap>>();

        private BattleMap _battleMap;

        public BattleMapLoader(
            MapGenerationSettings settings,
            BattleMapBuilder mapLayoutView,
            BattleSession gameData,
            MapModel mapModel, BattleDefinition battle,
            IShipSpawnClearance spawnClearance)
        {
            _settings = settings;
            _mapLayoutView = mapLayoutView;
            _gameData = gameData;
            _mapModel = mapModel;
            _battle = battle;
            _spawnClearance = spawnClearance;
        }

        public async Awaitable LoadAsync(CancellationToken cancellationToken)
        {
            MapSize mapSize = _gameData.MapSize;
            IReadOnlyList<PlayerSlot> players = _gameData.Players;
            // Prefab radii are read through the Unity API, so they are taken on the main thread.
            MapLayoutGenerator generator = new MapLayoutGenerator(_settings, _mapLayoutView.FeatureRadii);
            SurvivalLayoutGenerator survivalGenerator = new SurvivalLayoutGenerator(_settings, _mapLayoutView.FeatureRadii);
            // DictionaryWrapper builds its dictionaries on first read; build them here so the worker only reads.
            MapSizeSettings size = _settings.GetSize(mapSize);
            bool useLegacyMiningLayout = _battle.Map.Type == MapType.Survival &&
                _gameData.PendingBattleSave?.CaptureSites.Length == SurvivalSiteCounts.GetSiteCount(size, true);
            _settings.GetStationRadius(players[0].Faction);
            _settings.GetRockLayer(AsteroidSize.Large);
            MapLayout simulationLayout = _battle.Map.Type == MapType.Empty
                ? EmptyLayoutGenerator.Generate(_battle.Simulation,
                    EmptyLayoutGenerator.GetSpacing(_battle.Simulation.FleetA, _spawnClearance),
                    EmptyLayoutGenerator.GetSpacing(_battle.Simulation.FleetB, _spawnClearance))
                : null;

            await Awaitable.BackgroundThreadAsync();
            MapLayout layout = _battle.Map.Type == MapType.Survival
                ? survivalGenerator.Generate(_battle, useLegacyMiningLayout)
                : _battle.Map.Type == MapType.Empty ? simulationLayout
                : generator.Generate(mapSize, players, new Random(_battle.Map.Seed), _battle.Map.Seed,
                    _battle.Map.Planet, _battle.Map.CenterNebula);
            layout = new MapLayout(players.ToDictionary(player => player.Id, player => layout.GetStationPosition(player.Id)),
                layout.Zones, layout.Sites.Where(site => _battle.HasFeature(BattleFeatures.CaptureSites) &&
                    _battle.HasFeature(BattleFeatures.MiningSites)).ToArray(),
                layout.Lanes, layout.Fields, layout.SizeRange, layout.PlanetPosition, layout.Hazards,
                layout.DecorRocks, layout.EdgeMargin, layout.PlanetObstacleRadius, layout.Decorations);
            await Awaitable.MainThreadAsync();
            cancellationToken.ThrowIfCancellationRequested();

            PlanetMapProfileEntry profile = _settings.Profiles.Get(_battle.Map.Planet);
            PlanetAtmosphere atmosphere = _settings.Atmospheres.Get(profile.Biome);
            await _mapLayoutView.BuildAsync(layout, atmosphere, cancellationToken);
            _mapModel.SetLayout(layout);
            BattleMapTelemetry.Write(_battle, players, layout);
            Publish(new BattleMap(
                layout: layout,
                zoneViews: _mapLayoutView.ZoneViews,
                siteViews: _mapLayoutView.SiteViews,
                obstacles: _mapLayoutView.Obstacles,
                stationObstacles: CreateStationObstacles(layout, players)));
        }

        public void AddObserver(IObserver<BattleMap> observer)
        {
            if (_observers.Contains(observer))
            {
                return;
            }

            _observers.Add(observer);
            if (_battleMap != null)
            {
                observer.UpdateState(_battleMap);
            }
        }

        public void RemoveObserver(IObserver<BattleMap> observer)
        {
            _observers.Remove(observer);
        }

        private void Publish(BattleMap battleMap)
        {
            _battleMap = battleMap;
            foreach (IObserver<BattleMap> observer in _observers.ToArray())
            {
                observer.UpdateState(battleMap);
            }
        }

        private List<StationObstacle> CreateStationObstacles(MapLayout layout, IReadOnlyList<PlayerSlot> players)
        {
            List<StationObstacle> obstacles = new List<StationObstacle>(players.Count);
            foreach (PlayerSlot player in players)
            {
                if (!_battle.GetPlayer(player.Id).OwnsStation) continue;
                obstacles.Add(new StationObstacle(player.Id, layout.GetStationPosition(player.Id)));
            }

            return obstacles;
        }
    }
}
