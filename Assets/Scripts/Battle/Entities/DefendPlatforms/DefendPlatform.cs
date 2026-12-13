using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine.Rendering;
using System;
using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using VContainer;
using LifetimeScope = VContainer.Unity.LifetimeScope;
using VContainer.Internal;

namespace EmpireAtWar.Battle.Entities.DefendPlatforms
{
    public class DefendPlatform : EntityView, IIncomeProvider, IUnitExplosionFacade, IUnitDestroyedFacade, IInitializable,
        ILateDisposable
    {
        private TeamIncomeSource _teamIncome;
        private IHealthComponent _healthComponent;
        private HealthModel _healthModel;
        private CombatModifiers _combatModifiers;
        private float _buildTime;
        [SerializeField] private ConstructionComponent construction;

        public ConstructionComponent Construction => construction;
        public float ConstructionProgress => construction.Progress;
        public bool IsConstructing => construction.IsConstructing;
        public event Action<float> ConstructionProgressChanged
        {
            add => construction.ProgressChanged += value;
            remove => construction.ProgressChanged -= value;
        }

        private IUnitExplosionService _unitExplosionService;
        private IUnitWreckService _unitWreckService;
        private IUnitRenderStateComponent _renderState;
        private IWeaponComponent _weaponComponent;
        private IRadarModelObserver _radarModel;
        private ILayerService _layerService;

        [SerializeField] private Renderer[] explosionHullRenderers;
        private EntityComponentLifecycle _componentLifecycle;
        private LifetimeScope _scope;

        private PlayerId _owner;
        private DefendPlatformType _type;
        private Vector3 _startPosition;

        public event Action Destroyed;

        private DefendPlatformData Data { get; set; }

        public void PlayExplosion(UnitExplosionKind kind)
        {
            bool bigSound = _type is DefendPlatformType.Empress or DefendPlatformType.GolanIII;
            _unitExplosionService.Spawn(explosionHullRenderers, kind, soundOwner: _owner, bigSound: bigSound);
        }

        /// <summary>One team member's share; every allied economy receives this amount.</summary>
        public float Income => _teamIncome.Income;

        [Inject]
        private void Construct(
            IPlayerRoster playerRoster,
            IPlayerRegistry playerRegistry,
            IFactionResearchModelObserver research,
            IHealthComponent healthComponent,
            HealthModel healthModel,
            CombatModifiers combatModifiers,
            float buildTime,
            IUnitWreckService unitWreckService,
            IUnitRenderStateComponent renderState,
            IUnitExplosionService unitExplosionService,
            ILayerService layerService,
            IWeaponComponent weaponComponent,
            IRadarModelObserver radarModel,
            ContainerLocal<IReadOnlyList<IMonoComponent>> monoComponents,
            LifetimeScope scope,
            Vector3 startPosition,
            PlayerId owner, DefendPlatformData data, DefendPlatformType type)
        {
            _healthComponent = healthComponent;
            _healthModel = healthModel;
            _combatModifiers = combatModifiers;
            _buildTime = buildTime;
            _startPosition = startPosition;
            _owner = owner;
            _type = type;
            _componentLifecycle = new EntityComponentLifecycle(monoComponents.Value);
            _unitWreckService = unitWreckService;
            _renderState = renderState;
            _unitExplosionService = unitExplosionService;
            _scope = scope;
            _layerService = layerService;
            _weaponComponent = weaponComponent;
            _radarModel = radarModel;
            Data = data;
            _teamIncome = new TeamIncomeSource(data.Income, construction, research, playerRoster, playerRegistry, owner);
        }

        public void Initialize()
        {
            _healthComponent.HealthModelObserver.OnDestroy += HandleDestroyed;
            _radarModel.Enemies.ItemAdded += HandleEnemyAdded;
            transform.position = _startPosition;
            construction.ProgressChanged += HandleConstructionProgress;
            construction.Begin(_buildTime);
            _teamIncome.Register();
        }

        public void LateDispose()
        {
            Release(false);
        }

        private void Release(bool playDeathEffects)
        {
            _healthComponent.HealthModelObserver.OnDestroy -= HandleDestroyed;
            _radarModel.Enemies.ItemAdded -= HandleEnemyAdded;
            construction.ProgressChanged -= HandleConstructionProgress;
            if (!_componentLifecycle.Release())
            {
                return;
            }
            _teamIncome.Release();
            if (playDeathEffects)
            {
                _layerService.Apply(gameObject, LayerKey.Dead, true);
                Destroyed?.Invoke();
                EntityComponentData componentData = Data.ComponentData;
                PlayExplosion(UnitExplosionKind.Destruction);
                // The explosion hides the swap: the wreck appears as the platform entity is destroyed.
                if (Data.Wreck != null)
                {
                    _unitWreckService.Spawn(Data.Wreck, transform, _renderState.WreckUserValue, componentData.DestroyDelay);
                }

                Destroy(_scope.gameObject, componentData.DestroyDelay);
            }
        }

        private void HandleDestroyed() => Release(true);

        // Every detected enemy becomes a base target for the station's weapons.
        private void HandleEnemyAdded(ObservableList<IEntity> sender, ListChangedEventArgs<IEntity> args) =>
            _weaponComponent.AddBaseTarget(args.item);

        private void HandleConstructionProgress(float progress)
        {
            _healthModel.SetConstructionProgress(progress);
            _combatModifiers.SetConstructionActive(progress < 1f);
        }
    }
}
