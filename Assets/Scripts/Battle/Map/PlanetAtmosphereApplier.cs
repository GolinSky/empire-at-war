using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Map
{
    public sealed class PlanetAtmosphereApplier : IInitializable, ILateDisposable, IObserver<BattleMap>
    {
        private readonly IGameModelObserver _gameModel;
        private readonly MapGenerationSettings _settings;
        private readonly BattleAtmosphere _view;
        private readonly INotifier<BattleMap> _battleMap;
        private readonly BattleDefinition _battle;

        public PlanetAtmosphereApplier(IGameModelObserver gameModel, MapGenerationSettings settings,
            BattleAtmosphere view, INotifier<BattleMap> battleMap, BattleDefinition battle)
        {
            _gameModel = gameModel;
            _settings = settings;
            _view = view;
            _battleMap = battleMap;
            _battle = battle;
        }

        public void Initialize() => _battleMap.AddObserver(this);

        public void LateDispose() => _battleMap.RemoveObserver(this);

        public void UpdateState(BattleMap battleMap)
        {
            PlanetMapProfileEntry profile = _settings.Profiles.Get(_gameModel.PlanetType);
            _view.Apply(_settings.Atmospheres.Get(profile.Biome), _settings.Atmospheres.GetSunFlare(_battle.Map.Seed));
        }
    }
}
