using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.Time;
using VContainer;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// Exposes each fighter as a hardpoint so existing weapons can target and destroy them individually.
    /// </summary>
    [LifecycleOrder(Initialize = LifecycleOrders.HEALTH_INITIALIZE)]
    public sealed class SquadronHealthComponent : MonoComponent<SquadronHealthModel>, ISquadronHealthComponent,
        IHealthModelObserver, IHealthTooltipObserver, ISquadronMembersFacade, IReplenishWingmenFacade,
        IInitializable, ITickable, ILateDisposable
    {
        private ITimer _regenerateShieldsTimer;
        private readonly ITimer _shieldRecoveryTimer = TimerFactory.ConstructTimer();
        private bool _shieldRecovering;

        [SerializeField] private List<FighterHardPoint> fighters;
        private readonly List<IHardPointTarget> _liveUnits = new List<IHardPointTarget>();
        private CombatModifiers _modifiers;
        private HardPointTarget[] _adapters = Array.Empty<HardPointTarget>();

        private PlayerId _owner;

        private bool _isReleased;

        public event Action OnValueChanged
        {
            add => Model.OnValueChanged += value;
            remove => Model.OnValueChanged -= value;
        }

        public event Action OnDestroy
        {
            add => Model.OnDestroy += value;
            remove => Model.OnDestroy -= value;
        }

        private SquadronData Data { get; set; }

        public int FighterCount => fighters.Count;
        public bool CanReplenishWingmen => Model.CanReplenishWingmen;
        public void ReplenishWingmen() => Model.ReplenishWingmen();
        public IReadOnlyList<IHardPointTarget> Members => _adapters;
        public bool Destroyed => Model.IsDestroyed;
        public IHealthModelObserver HealthModelObserver => this;
        public ShipClass ShipClass => Model.ShipClass;
        public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Model.Members;
        public float Hull => Model.Hull;
        public float MaxHull => Model.MaxHull;
        public float MaxShields => Model.MaxShields;
        public bool IsShieldRecovering => _shieldRecovering && !_shieldRecoveryTimer.IsComplete;
        public float ShieldRegeneration => Model.IsShieldSuppressed || IsShieldRecovering ? 0f
            : ShieldRegenFractionPerTick * Model.AliveMaxShields;
        private float ShieldRegenFractionPerTick =>
            Model.ShieldRegenFractionPerSecond * Model.ShieldRegenerateDelay * _modifiers.ShieldRegenMultiplier;
        public float ShieldRegenerationInterval => Model.ShieldRegenerateDelay;
        public float HullPercentage => Model.HullPercentage;
        public float Shields => Model.Shields;
        public float ShieldPercentage => Model.ShieldPercentage;
        public bool IsDestroyed => Model.IsDestroyed;
        public bool IsLostShieldGenerator => false;
        public bool HasUnits => Model.HasUnits;
        public bool HasLiveHardPoints => Model.HasLiveHardPoints;
        public bool HasShields => Model.HasShields;
        public PlayerId Owner => _owner;

        [Inject]
        private void Construct(SquadronHealthModel model, CombatModifiers modifiers,
            PlayerId owner, SquadronData data)
        {
            Data = data;
            SetModel(model);
            _modifiers = modifiers;
            _owner = owner;
        }

        public void Initialize()
        {
            HardPointModel[] members = new HardPointModel[fighters.Count];
            _adapters = new HardPointTarget[fighters.Count];
            for (int i = 0; i < fighters.Count; i++)
            {
                members[i] = new HardPointModel(id: fighters[i].Id, hardPointType: fighters[i].HardPointType);
            }

            Model.InitializeMembers(members);
            _modifiers.Changed += Model.RefreshStatModifiers;
            for (int i = 0; i < fighters.Count; i++)
            {
                _adapters[i] = new HardPointTarget(model: members[i], view: fighters[i],
                    pivot: fighters[i].Transform);
            }

            _regenerateShieldsTimer = TimerFactory.ConstructTimer(Model.ShieldRegenerateDelay);
            _shieldRecovering = false;
            _modifiers.Changed += HandleShieldSuppressionChanged;
            HandleShieldSuppressionChanged();
        }

        private void HandleShieldSuppressionChanged()
        {
            if (Model.IsShieldSuppressed == _modifiers.IsShieldSuppressed) return;
            bool suppressed = _modifiers.IsShieldSuppressed;
            _shieldRecovering = !suppressed;
            if (!suppressed) _shieldRecoveryTimer.ChangeDelay(_modifiers.ShieldRecoveryDelay).StartTimer();
            Model.SetShieldSuppressed(suppressed);
        }

        public void LateDispose() => Release();

        public void Respawn()
        {
            _isReleased = false;
            Initialize();
        }

        public void Tick()
        {
            if (_isReleased || Model.IsDestroyed) return;
            Model.RepairHull(Data.HullRepairPerSecond * Time.deltaTime);
            if (Model.IsShieldSuppressed || IsShieldRecovering || !_regenerateShieldsTimer.IsComplete) return;

            Model.RegenerateShields(ShieldRegenFractionPerTick);
            _regenerateShieldsTimer.StartTimer();
        }

        public override void Release()
        {
            if (_isReleased)
            {
                return;
            }

            _isReleased = true;
            _modifiers.Changed -= Model.RefreshStatModifiers;
            _modifiers.Changed -= HandleShieldSuppressionChanged;
            foreach (HardPointTarget adapter in _adapters)
            {
                adapter.Dispose();
            }
        }

        public void ApplyDamage(float damage, DamageType damageType, int shipUnitId) =>
            Model.ApplyDamage(damage, damageType, shipUnitId);

        public void Kill() => Model.Kill();

        /// <summary>Live fighters; once all are dead the wrecks are returned so callers never get an empty set.</summary>
        public IHardPointTarget[] GetShipUnits(HardPointType hardPointType)
        {
            CopyLiveUnits(_liveUnits);
            return _liveUnits.Count > 0 ? _liveUnits.ToArray() : _adapters;
        }

        public void CopyShipUnits(List<IHardPointTarget> destination)
        {
            CopyLiveUnits(destination);
            if (destination.Count > 0) return;
            // Indexed adds: Mono's AddRange copies an ICollection through a temporary array.
            for (int i = 0; i < _adapters.Length; i++) destination.Add(_adapters[i]);
        }

        private void CopyLiveUnits(List<IHardPointTarget> destination)
        {
            destination.Clear();
            foreach (HardPointTarget adapter in _adapters)
            {
                if (!adapter.IsDestroyed) destination.Add(adapter);
            }
        }
    }
}
