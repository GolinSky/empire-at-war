using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using EmpireAtWar.Lifecycle;
using VContainer;
using VContainer.Internal;
using IEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// Squadron-level order handling. The player commands the squadron; each fighter flies on its own
    /// through <see cref="SquadronPilot"/>, and weapons fire whenever a nose lines up with an enemy.
    /// A destroyed squadron is not destroyed as a GameObject: the squadron pool despawns and later respawns it.
    /// </summary>
    public sealed class Squadron : EntityView, ISquadronFacade, IInitializable, ITickable,
        ILateDisposable, IPooledEntityEvents
    {
        // Dev telemetry: one periodic order/position row per squadron.
        private const float TELEMETRY_SAMPLE_INTERVAL = 5f;
        private float _nextTelemetrySample;

        private ISquadronFlightComponent _flight;
        private SquadronIconComponent _icon;
        private bool _isReplica;
        private ISquadronHealthComponent _health;
        private IRadarComponent _radar;
        private IWeaponComponent _weapon;
        private IWeaponFireEvents _weaponFireEvents;
        private IShipSfxService _shipSfxService;
        private ISelectionModelObserver _selectionModel;
        private IReadOnlyList<IAudioDialogShipComponent> _audioDialogs;
        private ILayerService _layerService;
        private IAbilitySlotsFacade _abilityCaster;
        private CombatModifiers _modifiers;

        private UnitOrderModel _orders;
        private SquadronPilot _pilot;
        private SquadronOrderRunner _runner;
        private Action<float> _updateOrder;
        private SquadronReplicaAnchor _replicaAnchor;
        private SquadronOrderScheduler _orderScheduler;
        private IEntityPoolActivation _poolActivation;
        private LifecycleTickGate _tickGate;
        private FighterPoseBatch _poseBatch;
        private ShipSfxHandle _audioHandle;
        [SerializeField] private bool playDestructionSound;
        private SfxProfile _destructionSound;
        private ShipUnitAudioProfile _unitAudio;
        private SfxProfile _moveSound;
        private EntityComponentLifecycle _componentLifecycle;
        private IReadOnlyList<IRespawnable> _respawnables;
        private IReadOnlyList<IDespawnable> _despawnables;
        private SFoilsModel _sFoils;
        private IReadOnlyList<ISFoilsComponent> _sFoilsViews;

        private PlayerId _owner;
        private SquadronType _squadronType;

        private bool _isReleased;

        public event Action Released;
        public event Action Respawned;
        public event Action Despawned;

        private SquadronData Data { get; set; }

        public Vector3 WorldPosition => _flight.Centroid;
        public float NavigationRadius => Data.NavigationRadius;
        // Online clients show the host's order (see ApplyReplicaOrder).
        public UnitOrderType CurrentOrder => _replicaOrder ?? _orders.Current;
        internal IEntity AttackTarget => CurrentOrder == UnitOrderType.Attack ? _orders.Target : null;
        public int OrderRevision => _orders.Revision;
        private UnitOrderType? _replicaOrder;
        public bool IsDestroyed => _health.Destroyed;
        public long EntityId { get; private set; }

        /// <summary>
        /// True once nothing applied to the dead squadron is still running: abilities and timed effects would
        /// otherwise end on, or carry over to, the next life.
        /// </summary>
        public bool CanRespawn
        {
            get
            {
                if (_modifiers.HasTemporaryEffects) return false;
                foreach (ShipAbilitySlot slot in _abilityCaster.Slots)
                {
                    if (slot.State == ShipAbilityState.Active) return false;
                }

                return true;
            }
        }

        [Inject]
        private void Construct(ISquadronFlightComponent flight, ISquadronHealthComponent health, IRadarComponent radar,
            IWeaponComponent weapon, ILayerService layerService, UnitOrderModel orders,
            SquadronPilot pilot, SquadronOrderRunner runner,
            IEntityPoolActivation poolActivation, ShipSfxHandle audioHandle, ContainerLocal<IReadOnlyList<IMonoComponent>> monoComponents,
            IWeaponFireEvents weaponFireEvents, IShipSfxService shipSfxService, ShipSfxData sfxData, SquadronType squadronType,
            SFoilsModel sFoils, ContainerLocal<IReadOnlyList<ISFoilsComponent>> sFoilsViews,
            IAbilitySlotsFacade abilityCaster, ISelectionModelObserver selectionModel,
            CombatModifiers modifiers, ContainerLocal<IReadOnlyList<IRespawnable>> respawnables,
            ContainerLocal<IReadOnlyList<IDespawnable>> despawnables,
            ContainerLocal<IReadOnlyList<IAudioDialogShipComponent>> audioDialogs, SquadronData data, LifecycleTickGate tickGate,
            long entityId, FighterPoseBatch poseBatch, SquadronOrderScheduler orderScheduler, PlayerId owner,
            SquadronIconComponent icon, IMatchSession session, SquadronReplicaAnchor replicaAnchor)
        {
            _replicaAnchor = replicaAnchor;
            EntityId = entityId;
            _owner = owner;
            _squadronType = squadronType;
            _flight = flight;
            _icon = icon;
            _isReplica = !session.IsAuthority;
            _health = health;
            _radar = radar;
            _weapon = weapon;
            _weaponFireEvents = weaponFireEvents;
            _shipSfxService = shipSfxService;
            _unitAudio = sfxData.GetUnit(squadronType);
            _destructionSound = sfxData.MediumUnitExplosion;
            _moveSound = sfxData.Acceleration;
            _selectionModel = selectionModel;
            _audioDialogs = audioDialogs.Value;
            _sFoils = sFoils;
            _sFoilsViews = sFoilsViews.Value;
            _orders = orders;
            _pilot = pilot;
            _runner = runner;
            _updateOrder = UpdateOrder;
            _runner.MoveOrdered += PlayMoveAudio;
            _runner.AttackOrdered += PlayAttackAudio;
            _orderScheduler = orderScheduler;
            _layerService = layerService;
            _abilityCaster = abilityCaster;
            _modifiers = modifiers;
            _respawnables = respawnables.Value;
            _despawnables = despawnables.Value;
            _poolActivation = poolActivation;
            _tickGate = tickGate;
            _poseBatch = poseBatch;
            Data = data;
            _audioHandle = audioHandle;
            _componentLifecycle = new EntityComponentLifecycle(monoComponents.Value);
        }

        public void Initialize()
        {
            _health.HealthModelObserver.OnDestroy += HandleDestroyed;
            _radar.Enemies.ItemAdded += HandleEnemyAdded;
            _weaponFireEvents.ShotEmitted += HandleShotEmitted;
            _sFoils.Changed += HandleSFoilsChanged;
            foreach (var view in _sFoilsViews) view.SetClosed(_sFoils.IsClosed, true);
            foreach (IAudioDialogShipComponent audioDialog in _audioDialogs)
                _selectionModel.OnSelected += audioDialog.HandleSelection;
            _runner.Start();
            _replicaAnchor.Reset();
            _runner.StaggerTargetSearch();
            _orderScheduler.Register(_updateOrder);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _nextTelemetrySample = Time.time + TELEMETRY_SAMPLE_INTERVAL;
            RecordTelemetry("start", "Squadron entered the battle.");
#endif
        }

        public void LateDispose() => Release(false);

        /// <summary>Takes a squadron that never fought straight out of the battle, ready to be respawned.</summary>
        public void Stow()
        {
            Release(false);
            Despawn();
        }

        /// <summary>Takes the dead squadron out of the battle once its death presentation has ended.</summary>
        public void Despawn()
        {
            _poseBatch.CompletePlacement();
            _tickGate.SetTicking(false);
            Despawned?.Invoke();
            foreach (IDespawnable part in _despawnables) part.Despawn();
            _poolActivation.SetActive(false);
        }

        /// <summary>Brings a despawned squadron back as a fresh one; listeners of the previous life are dropped.</summary>
        public void Respawn(Vector3 position, Quaternion rotation)
        {
            _poseBatch.CompletePlacement();
            _poolActivation.SetActive(true);
            // Health first: restoring the fighters' views must precede the formation and trail reset.
            _health.Respawn();
            _flight.Respawn(position, rotation);
            Respawned?.Invoke();
            foreach (IRespawnable part in _respawnables) part.Respawn();
            Released = null;
            _isReleased = false;
            _componentLifecycle.Restart();
            _sFoils.SetClosed(false);
            Initialize();
            _tickGate.SetTicking(true);
        }

        public void Tick() => Tick(Time.deltaTime);

        internal void Tick(float deltaTime)
        {
            if (_isReleased)
            {
                return;
            }

            _runner.RetireLostTargets();

            // On replicas the root still holds the host pose ClientReplicationReceiver applied in the last LateTick.
            Vector3 previousPosition = _flight.Centroid;
            if (_isReplica) _replicaAnchor.Steer(previousPosition, deltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.SquadronPilot.Auto())
#endif
            _pilot.Tick(deltaTime);
            _runner.UpdatePace(deltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.SquadronFlight.Auto())
#endif
            _flight.Step(deltaTime);
            // Local flight has overwritten the root; the marker follows the replicated motion, not the fighters.
            Vector3 markerCentroid = _isReplica ? previousPosition : _flight.Centroid;
            _icon.AdvanceAnchor(markerCentroid, deltaTime);
            if (deltaTime > 0f && !_pilot.HasArrived)
            {
                float speed = Vector3.Distance(previousPosition, _flight.Centroid) / deltaTime;
                if (speed > 0f)
                    _shipSfxService.TryHoldEngine(_audioHandle, _unitAudio.Engine, _flight.Centroid,
                        Mathf.Clamp01(speed / _flight.Data.CruiseSpeed), 1f);
            }
        }

        private void HandleDestroyed() => Release(true);

        private void HandleSFoilsChanged()
        {
            foreach (var view in _sFoilsViews) view.SetClosed(_sFoils.IsClosed, false);
        }

        private void HandleShotEmitted(WeaponProfile profile, Transform muzzle, float shotInterval) =>
            _shipSfxService.TryPlayWeaponShot(_audioHandle, profile, muzzle, shotInterval);

        public void MoveTo(Vector3 worldPosition, PaceCluster pace = null) => _runner.MoveTo(worldPosition, pace);

        public void Attack(IEntity target, Vector3 formationOffset, PaceCluster pace = null) =>
            _runner.Attack(target, formationOffset, pace);

        // Approach speed for the pace cluster; a squadron that cannot fly never holds the cluster back.
        internal float PaceSpeed => _runner.PaceSpeed;

        public void CastAbility(ShipAbilityId id, IEntity target, float range) => _runner.CastAbility(id, target, range);

        public void AttackMoveTo(Vector3 worldPosition) => AttackMoveTo(worldPosition, null);

        public void AttackMoveTo(Vector3 worldPosition, PaceCluster pace) => _runner.AttackMoveTo(worldPosition, pace);

        public void Guard(IEntity friendly, Vector3 offset) => _runner.Guard(friendly);

        public void MoveAlong(IReadOnlyList<Vector3> waypoints) => _runner.MoveAlong(waypoints);

        public void Hunt() => _runner.Hunt();

        public void Retreat(Vector3 destination) => _runner.Retreat(destination);

        public void Stop() => _runner.Stop();

        /// <summary>
        /// Online client: the host's order. Clients only replay attacks, for the fighters' swarm; once the host
        /// gives another order the replayed engagement is dropped. New moves get their sound and voice line.
        /// </summary>
        public void ApplyReplicaOrder(UnitOrderType order, bool isNewOrder)
        {
            _replicaOrder = order;
            if (!IsEngagingOrder(order) && IsEngagingOrder(_orders.Current)) Stop();
            if (isNewOrder && order.IsMoveOrder()) PlayMoveAudio(_flight.Centroid);
        }

        private static bool IsEngagingOrder(UnitOrderType order) =>
            order.IsAttackOrder() || order == UnitOrderType.UseAbility;

        private void PlayMoveAudio(Vector3 destination)
        {
            _shipSfxService.TryPlayOneShot(_audioHandle, _moveSound, _flight.Centroid);
            foreach (IAudioDialogShipComponent audioDialog in _audioDialogs) audioDialog.HandleMove(destination);
        }

        private void PlayAttackAudio(IEntity target)
        {
            foreach (IAudioDialogShipComponent audioDialog in _audioDialogs)
                audioDialog.HandleAttack(target.GetFacade<IEntityTransformFacade>().Transform.position);
        }

        private void HandleEnemyAdded(ObservableList<IEntity> sender, ListChangedEventArgs<IEntity> args)
        {
            IEntity entity = args.item;
            if (entity.Status.HasUnits && entity.TryGetFacade(out IDamageableFacade healthFacade) &&
                !_weapon.HasTarget(healthFacade))
            {
                _weapon.AddTarget(new TargetGroup(entity.Health(), healthFacade, HardPointType.Any, entity),
                    AttackType.Base);
            }

            foreach (IAudioDialogShipComponent audioDialog in _audioDialogs) audioDialog.HandleEnemyDetected();
        }

        private void UpdateOrder(float elapsed)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Time.time >= _nextTelemetrySample)
            {
                _nextTelemetrySample = Time.time + TELEMETRY_SAMPLE_INTERVAL;
                RecordTelemetry("sample", "Periodic squadron order state.");
            }
#endif
            _runner.UpdateOrder(elapsed);
        }

        public bool IsEngaging => _runner.IsEngaging;

        public float IdleLeashRadius => _runner.IdleLeashRadius;

        private void RecordTelemetry(string kind, string reason)
        {
            if (!Application.isPlaying) return;

            IEntity target = _orders.Target;
            // Sampling and release can run before the order retires a destroyed target.
            float targetDistance = !SquadronTargetRules.IsAlive(target) ? -1f :
                PlanarGeometry.Distance(_flight.Centroid, target.GetFacade<IEntityTransformFacade>().Transform.position);
            SquadronTelemetry.Squadron(kind, _owner, EntityId, UnitKeys.Get(_squadronType), _orders.Current.ToString(),
                target == null ? 0L : target.Id, _runner.Engaged == null ? 0L : _runner.Engaged.Id, _flight.Centroid,
                targetDistance, _health.HealthModelObserver.Hull, _health.HealthModelObserver.Shields, reason);
        }

        private void Release(bool destroyed)
        {
            _health.HealthModelObserver.OnDestroy -= HandleDestroyed;
            if (_isReleased)
            {
                return;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (destroyed) RecordTelemetry("destroyed", "Squadron destroyed.");
#endif
            _isReleased = true;
            _runner.LeavePace();
            _orderScheduler.Unregister(_updateOrder);
            _radar.Enemies.ItemAdded -= HandleEnemyAdded;
            _weaponFireEvents.ShotEmitted -= HandleShotEmitted;
            _sFoils.Changed -= HandleSFoilsChanged;
            foreach (IAudioDialogShipComponent audioDialog in _audioDialogs)
                _selectionModel.OnSelected -= audioDialog.HandleSelection;
            _shipSfxService.ReleaseShip(_audioHandle,
                destroyed && playDestructionSound ? _destructionSound : null, _flight.Centroid);
            _runner.Release();
            _componentLifecycle.Release();
            if (destroyed)
            {
                _layerService.Apply(gameObject, LayerKey.Dead, true);
            }

            Released?.Invoke();
        }

    }
}
