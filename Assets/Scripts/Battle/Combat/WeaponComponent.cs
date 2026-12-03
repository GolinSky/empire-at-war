using EmpireAtWar.Battle.Entities.Structures;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Utils;
using UnityEngine;
using VContainer;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Combat
{
    public class WeaponComponent: MonoComponent<WeaponModel>, IWeaponComponent, IInitializable, ITickable, IWeaponHitResolver,
        IWeaponFireEvents, IWeaponFacing, IRespawnable, IAutoPowerWeaponObserver, IWeaponTargetReplica, IArtilleryCapability
    {
        // The ship stops a bit inside its range so hardpoints on the far side of the hull still reach.
        private const float ENGAGE_RANGE_FACTOR = 0.8f;
        // A hull too large for its range stops near hull contact, give or take navigation slack.
        private const float CONTACT_ENGAGE_FACTOR = 1.15f;
        private const float HARD_POINT_APPROACH_RANGE_FACTOR = 0.95f;
        // Continuous weapons such as beams land their damage in ticks this far apart.
        public const float DAMAGE_TICK_INTERVAL = 0.1f;
        // A hardpoint that found nothing to fire at waits a random time in this range before selecting again,
        // so retries spread across frames. Target changes cancel the wait.
        private const float MIN_RETRY_INTERVAL = 0.25f;
        private const float MAX_RETRY_INTERVAL = 0.5f;
        // Seconds over which a ship's idle mounts open fire after its targets change.
        internal const float OPENING_SPREAD = 0.75f;
        // How often listed enemies are re-sorted nearest first; ships stagger it so sorts spread across frames.
        private const float GROUP_SORT_INTERVAL = 1f;
        // Facing weights are DPS in tenths, so the solver keeps integer scores.
        private const float FACING_WEIGHT_SCALE = 10f;
        // A visible hostile ship within this multiple of the weapon range keeps heavy guns off strikecraft.
        private const float SHIP_CONTACT_RANGE_FACTOR = 1.25f;

        private ISelectionModelObserver _selection;
        private IVisionService _visionService;
        private IPlayerRoster _playerRoster;
        private PlayerId _owner;
        private long _entityId;
        private ShipClass _attackerClass;
        private FactionType _faction;
        // The unit's own faction, which owns faction damage scales even when another player commands the unit.
        private FactionType _damageFaction;
        // Faction the unit was designed for; bolts take its color even when another faction owns the unit.
        private FactionType? _unitFaction;
        private string _telemetryName;

        [SerializeField] private List<WeaponHardPoint> hardPoints;
        [SerializeField] private float rangeMultiplier = 1f;
        private CombatAttackCoordinator _attackCoordinator;
        private CombatModifiers _modifiers;
        private WeaponsData _weaponsData;
        private float _warheadDamageMultiplier = 1f;
        private float _warheadReloadMultiplier = 1f;
        private DamageMatrixData _damageMatrix;
        private IncomingMissileRegistry _missiles;
        private DebugRangeCircleFactory _rangeCircleFactory;
        private ImpactEffects _impactPresenter;
        private ShotPoolPrewarmer _poolPrewarmer;
        private ArtilleryCapability _artillery;
        private List<TargetGroup> _attackDataList = new List<TargetGroup>();
        // Candidates in priority order: a hardpoint slot in the coordinator's target table and an index into
        // _candidateGroups. A group's candidates are contiguous; groups without candidates are not listed.
        private readonly List<TargetGroup> _candidateGroups = new List<TargetGroup>();
        private int[] _candidateSlots = new int[16];
        private int[] _candidateGroupIndices = new int[16];
        private int _candidateCount;
        private byte[] _groupEligibility = new byte[8];
        private readonly HashSet<TargetGroup> _subscribedGroups = new HashSet<TargetGroup>();
        // Groups whose target still had live hardpoints at the last rebuild. Destroyed hardpoints drop out
        // lazily, so a group turning into a wreck needs one more rebuild to aim at its dead hardpoints.
        private readonly HashSet<TargetGroup> _liveGroupsAtRebuild = new HashSet<TargetGroup>();
        private readonly Dictionary<IHardPointModel, Vector3> _targetPositions = new Dictionary<IHardPointModel, Vector3>();
        private readonly List<Vector3> _facingTargetPositions = new List<Vector3>();
        private readonly List<Vector3> _approachPoints = new List<Vector3>();
        private readonly List<IHardPointModel> _facingTargetUnits = new List<IHardPointModel>();
        private IEntity _facingHealthEntity;
        private IHealthModelObserver _facingHealth;
        // Index = hardpoint: its firepower share when choosing the hull facing.
        private int[] _facingWeights = Array.Empty<int>();
        private readonly WeaponFacingSolver _facingSolver = new WeaponFacingSolver();
        private TargetGroup _mainAttackData = null;
        // The main target came from a direct attack order (AttackType.OrderedTarget). Written only by SetMainTarget
        // together with _mainAttackData: a flag left set after its target cleared froze all target selection (2026-11-27).
        private bool _mainIsOrdered;
        // A visible hostile ship is near, refreshed with the group sort (see IgnoresStrikecraft).
        private bool _shipsNear;
        private Transform _viewTransform;
        private float _groupSortAt;
        // Scratch for re-sorting listed groups by distance.
        private readonly List<TargetGroup> _sortedGroups = new List<TargetGroup>();
        private readonly List<float> _groupDistances = new List<float>();
        private int[] _groupStarts = new int[8];
        private int[] _groupCounts = new int[8];
        private int[] _sortSlots = new int[16];
        private int[] _sortGroupIndices = new int[16];
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private DebugRangeCircle _attackRangeCircle;
#endif

        private int _targetVersion;
        // Target changes only mark candidates stale; the next reader rebuilds once for all of them.
        private bool _candidatesDirty;
        // The first candidate group is the main target's own block, added ahead of the listed groups.
        private bool _hasMainBlock;
        // Index = hardpoint: when it may select a target again.
        private float[] _retryAt = Array.Empty<float>();
        // Destroyed targets fail every candidate check already, so their candidates are dropped in bulk.
        private int _destroyedGroups;
        // Salvos waiting for their mount to finish turning.
        private readonly List<PendingSalvo> _turningSalvos = new List<PendingSalvo>();

        private bool _isReleased;
        private bool _isInitialized;
        // Online client: targets come from the host (IWeaponTargetReplica); local AI, radar and order picks are ignored.
        private bool _followsHost;
        // Attack-move: guns share out over the enemies they reach instead of all firing at one (see IsCrowded).
        private bool _spreadsFire;
        // Index = hardpoint: the group its last salvo started on.
        private TargetGroup[] _engagedGroups = Array.Empty<TargetGroup>();

        public event Action<WeaponProfile, Transform, float> ShotEmitted;
        public event Action<WeaponProfile, Transform, Vector3> MainBatterySalvoStarted;
        public event Action<TargetGroup, AttackType> TargetAdded;
        public event Action TargetReset;

        public float AttackDistance => Model.MaxWeaponRange * _modifiers.VisionMultiplier;

        public int ArtilleryRevision => _artillery == null ? 0 : _artillery.ArtilleryRevision;

        public float GetArtilleryRange(ShipClass targetClass) =>
            _artillery == null ? 0f : _artillery.GetArtilleryRange(targetClass);

        public TargetPreference PreferredTarget { get; private set; }

        [Inject]
        private void Construct(WeaponModel model, ISelectionModelObserver selection,
            CombatAttackCoordinator attackCoordinator, CombatModifiers modifiers, WeaponsData weaponsData,
            DamageMatrixData damageMatrix, DebugRangeCircleFactory rangeCircleFactory, IncomingMissileRegistry missiles,
            IVisionService visionService, IPlayerRoster playerRoster, PlayerId owner,
            ImpactEffects impactPresenter, ShotPoolPrewarmer poolPrewarmer,
            [Key(EntityBindType.ViewTransform)] Transform viewTransform, IMatchSession session,
            ShipClass attackerClass, long entityId)
        {
            _entityId = entityId;
            _attackerClass = attackerClass;
            _followsHost = !session.IsAuthority;
            _impactPresenter = impactPresenter;
            _poolPrewarmer = poolPrewarmer;
            _viewTransform = viewTransform;
            SetModel(model);
            _visionService = visionService;
            _playerRoster = playerRoster;
            _owner = owner;
            _missiles = missiles;
            _attackCoordinator = attackCoordinator;
            _modifiers = modifiers;
            _weaponsData = weaponsData;
            _damageMatrix = damageMatrix;
            _rangeCircleFactory = rangeCircleFactory;
            _selection = selection;
        }

        public void ConfigureWarheads(float damageMultiplier, float reloadMultiplier)
        {
            _warheadDamageMultiplier = damageMultiplier;
            _warheadReloadMultiplier = reloadMultiplier;
        }

        public void ConfigureUnitFaction(FactionType faction) => _unitFaction = faction;

        public void ConfigureArtillery(bool enabled) =>
            _artillery = enabled ? new ArtilleryCapability() : null;

        public void Initialize()
        {
            _isInitialized = true;
            _retryAt = new float[hardPoints.Count];
            _facingWeights = new int[hardPoints.Count];
            _engagedGroups = new TargetGroup[hardPoints.Count];
            _groupSortAt = Time.time + UnityEngine.Random.Range(0f, GROUP_SORT_INTERVAL);
            _attackCoordinator.Register(this);

            // Every hardpoint fires to its own weapon's range; nebulae and other vision effects scale it.
            FactionType faction = _playerRoster.Get(_owner).Faction;
            _faction = faction;
            FactionType boltFaction = _unitFaction ?? faction;
            _damageFaction = boltFaction;
            _telemetryName = _viewTransform.name.Replace("(Clone)", string.Empty);
            List<WeaponProfile> profiles = new List<WeaponProfile>(hardPoints.Count);
            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint hardPoint = hardPoints[i];
                WeaponProfile profile = _weaponsData.GetProfile(hardPoint.WeaponType, boltFaction)
                    .WithRangeMultiplier(rangeMultiplier)
                    .WithWarheadMultipliers(_warheadDamageMultiplier, _warheadReloadMultiplier);
                profiles.Add(profile);
                _facingWeights[i] = Mathf.Max(1, Mathf.RoundToInt(profile.DamagePerSecond * FACING_WEIGHT_SCALE));
                hardPoint.SetData(profile, profile.Range, _damageMatrix.MissSpread,
                    this, _attackCoordinator, _modifiers, _impactPresenter, _missiles, _poolPrewarmer,
                    _attackerClass.IsStrikecraft());
                hardPoint.PrepareEffects();
                hardPoint.ShotEmitted += OnShotEmitted;
                hardPoint.MainBatterySalvoStarted += OnMainBatterySalvoStarted;
                hardPoint.AttackEmitted += OnAttackEmitted;
                if (_artillery != null)
                    _artillery.RegisterMount(hardPoint, profile.Family, _viewTransform.position);
            }

            if (_artillery != null)
                _artillery.UpdateVisionMultiplier(_modifiers.VisionMultiplier);
            _modifiers.Changed += OnModifiersChanged;
            _poolPrewarmer.RequestPrewarm(profiles, _attackerClass.IsStrikecraft());
            Dictionary<ShipClass, float> engagementRanges = new Dictionary<ShipClass, float>();
            float maxRange = 0f;
            foreach (ShipClass targetClass in (ShipClass[])Enum.GetValues(typeof(ShipClass)))
                engagementRanges.Add(targetClass,
                    WeaponEngagementRange.Calculate(profiles, targetClass, _damageMatrix));
            foreach (WeaponProfile profile in profiles)
                maxRange = Mathf.Max(maxRange, profile.Range);
            Model.SetRanges(maxRange, engagementRanges);
            PreferredTarget = GetLoadoutPreference(profiles);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _attackRangeCircle = _rangeCircleFactory.Create("AttackRange", Color.red, _selection);
#endif
        }

        public void Respawn()
        {
            foreach (WeaponHardPoint hardPoint in hardPoints)
            {
                hardPoint.RestartAttackSequence();
            }

            _isReleased = false;
            Initialize();
        }

        private void OnDestroy()
        {
            // Editor previews (e.g. icon rendering) instantiate the prefab without injection or Initialize.
            if (!_isInitialized) return;
            Release();
        }

        public override void Release()
        {
            if (_isReleased)
            {
                return;
            }

            _isReleased = true;
            _spreadsFire = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_attackRangeCircle != null) { _attackRangeCircle.Destroy(); _attackRangeCircle = null; }
#endif
            _modifiers.Changed -= OnModifiersChanged;
            _attackCoordinator.Unregister(this);
            if (_artillery != null)
                _artillery.Clear();
            foreach (WeaponHardPoint hardPoint in hardPoints)
            {
                hardPoint.ShotEmitted -= OnShotEmitted;
                hardPoint.MainBatterySalvoStarted -= OnMainBatterySalvoStarted;
                hardPoint.AttackEmitted -= OnAttackEmitted;
                hardPoint.ReleaseAttackSequence();
            }

            foreach (TargetGroup group in _subscribedGroups)
            {
                group.Destroyed -= OnGroupDestroyed;
            }
            _subscribedGroups.Clear();
            _liveGroupsAtRebuild.Clear();
            _candidatesDirty = false;
            ReleaseCandidates();
            // Native sweep buffers; a reused view reallocates them on its next Burst solve.
            _facingSolver.Dispose();
            _targetPositions.Clear();
            _turningSalvos.Clear();
            _attackDataList.Clear();
            SetMainTarget(null, false);
            _shipsNear = false;
        }

        private void OnModifiersChanged()
        {
            if (_artillery != null)
                _artillery.UpdateVisionMultiplier(_modifiers.VisionMultiplier);
            bool changed = false;
            foreach (WeaponHardPoint hardPoint in hardPoints)
                changed |= hardPoint.RefreshTiming();
            if (changed) _attackCoordinator.RetimeSequences(this);
        }

        private void OnShotEmitted(WeaponProfile profile, Transform muzzle, float effectiveInterval)
        {
            BattleTelemetry.RecordShot(_faction, _telemetryName);
            if (ShotEmitted != null) ShotEmitted.Invoke(profile, muzzle, effectiveInterval);
        }

        private void OnMainBatterySalvoStarted(WeaponProfile profile, Transform muzzle, Vector3 aimPoint)
        {
            if (MainBatterySalvoStarted != null) MainBatterySalvoStarted.Invoke(profile, muzzle, aimPoint);
        }

        private void OnAttackEmitted(TargetGroup attackData)
        {
            if (_followsHost || attackData.IsDestroyed ||
                !_playerRoster.IsHostile(_owner, attackData.TargetEntity.Owner)) return;
            _visionService.Reveal(attackData.TargetEntity.Owner, _entityId, _visionService.FiringRevealSeconds);
        }

        public void AddTarget(TargetGroup attackData, AttackType attackType)
        {
            if (_followsHost) return;
            ApplyTarget(attackData, attackType);
            if (TargetAdded != null) TargetAdded.Invoke(attackData, attackType);
        }

        public void AddReplicaTarget(TargetGroup attackData, AttackType attackType) =>
            ApplyTarget(attackData, attackType);

        public void ResetReplicaTarget() => ApplyReset();

        public bool RemoveTargetsOf(long entityId, out AttackType? mainType)
        {
            TargetGroup main = _mainAttackData;
            bool wasMain = main != null && main.TargetEntity.Id == entityId;
            mainType = wasMain ? _mainIsOrdered ? AttackType.OrderedTarget : AttackType.MainTarget : (AttackType?)null;
            if (wasMain)
            {
                SetMainTarget(null, false);
            }
            bool removed = wasMain;
            for (int i = _attackDataList.Count - 1; i >= 0; i--)
            {
                TargetGroup group = _attackDataList[i];
                if (group.TargetEntity.Id != entityId) continue;
                _attackDataList.RemoveAt(i);
                UnsubscribeIfUnused(group);
                removed = true;
            }

            if (wasMain) UnsubscribeIfUnused(main);
            if (removed) InvalidateCandidates();
            return removed;
        }

        private void ApplyTarget(TargetGroup attackData, AttackType attackType)
        {
            if (_isReleased) return;

            switch (attackType)
            {
                case AttackType.Base:
                {
                    if (HasSameSource(attackData))
                    {
                        return;
                    }

                    _attackDataList.Add(attackData);
                    Subscribe(attackData);
                    AddGroupCandidates(attackData);
                    break;
                }
                case AttackType.MainTarget:
                case AttackType.OrderedTarget:
                {
                    TargetGroup previousMain = _mainAttackData;
                    SetMainTarget(attackData, attackType == AttackType.OrderedTarget);
                    Subscribe(attackData);

                    bool isListed = !HasSameSource(attackData);
                    if (isListed)
                    {
                        _attackDataList.Add(attackData);
                    }

                    UnsubscribeIfUnused(previousMain);
                    SwitchMainCandidates(attackData, isListed);
                    break;
                }
            }
        }

        private bool CanAcquire(TargetGroup group) =>
            !group.IsDestroyed && group.CanAcquireTarget && _visionService.IsVisible(_owner, group.TargetEntity);

        private void SetMainTarget(TargetGroup attackData, bool isOrdered)
        {
            _mainAttackData = attackData;
            _mainIsOrdered = isOrdered;
        }

        private bool IsStrikecraftOrdered => _mainIsOrdered && _mainAttackData.TargetClass.IsStrikecraft();

        // The main target is a ship, or a visible hostile ship is near.
        private bool IsEngagedWithShips =>
            _shipsNear || _mainAttackData != null && !_mainAttackData.TargetClass.IsStrikecraft();

        /// <summary>
        /// Heavy guns (weapons built for ships) leave strikecraft to lasers and point defense while the ship fights a
        /// ship or one is near. A direct attack order on strikecraft opens them to every gun.
        /// </summary>
        internal bool IgnoresStrikecraft(WeaponHardPoint weapon) =>
            weapon.ShipsOnly ||
            weapon.PreferredTarget == TargetPreference.Ships && IsEngagedWithShips && !IsStrikecraftOrdered;

        /// <summary>An ordered strikecraft target comes first for heavy guns too; the main block leads the candidates.</summary>
        internal TargetPreference GetSelectionPreference(WeaponHardPoint weapon) =>
            IsStrikecraftOrdered && weapon.PreferredTarget == TargetPreference.Ships
                ? TargetPreference.Any
                : weapon.PreferredTarget;

        private bool CanEngage(WeaponHardPoint weapon, ShipClass targetClass) =>
            weapon.CanEngage(targetClass) && (!targetClass.IsStrikecraft() || !IgnoresStrikecraft(weapon));

        /// <summary>
        /// Updates whether a visible hostile ship is within <see cref="SHIP_CONTACT_RANGE_FACTOR"/> of the weapon
        /// range. A change re-runs target selection. Main target changes re-run it on their own.
        /// </summary>
        private void RefreshShipsNear()
        {
            bool near = HasShipNear();
            if (near == _shipsNear) return;
            _shipsNear = near;
            // Picks captured under the old rule fall back at commit; waiting mounts select again now.
            _targetVersion++;
            CancelWaits();
        }

        private bool HasShipNear()
        {
            float range = AttackDistance * SHIP_CONTACT_RANGE_FACTOR;
            float rangeSquared = range * range;
            Vector3 origin = _viewTransform.position;
            for (int i = 0; i < _attackDataList.Count; i++)
            {
                TargetGroup group = _attackDataList[i];
                if (group.TargetClass.IsStrikecraft() || !CanAcquire(group)) continue;
                Vector3 offset = group.TargetEntity.GetFacade<IEntityTransformFacade>().Transform.position - origin;
                // Planar, like weapon range.
                if (offset.x * offset.x + offset.z * offset.z <= rangeSquared) return true;
            }

            return false;
        }

        // Strikecraft only when anti-strikecraft weapons carry most of the firepower, e.g. a laser corvette.
        private static TargetPreference GetLoadoutPreference(List<WeaponProfile> profiles)
        {
            float strikecraftDps = 0f;
            float shipsDps = 0f;
            foreach (WeaponProfile profile in profiles)
            {
                if (profile.StrikecraftOnly || profile.PreferredTarget == TargetPreference.Strikecraft)
                    strikecraftDps += profile.DamagePerSecond;
                else if (profile.PreferredTarget == TargetPreference.Ships) shipsDps += profile.DamagePerSecond;
            }

            return strikecraftDps > shipsDps ? TargetPreference.Strikecraft : TargetPreference.Ships;
        }

        public float GetEngagementRange(ShipClass targetClass) =>
            Model.GetEngagementRange(targetClass) * _modifiers.VisionMultiplier;

        public bool HasEnoughRange(float distance, float contactDistance, ShipClass targetClass)
        {
            return distance <= Mathf.Max(GetEngagementRange(targetClass) * ENGAGE_RANGE_FACTOR,
                contactDistance * CONTACT_ENGAGE_FACTOR);
        }

        public bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass)
        {
            return distance <= Mathf.Max(GetEngagementRange(targetClass), contactDistance * CONTACT_ENGAGE_FACTOR);
        }

        public bool MainBatteryReaches(IEntity target, float contactDistance, float reachFactor, bool isHolding)
        {
            Vector3 pivot = _viewTransform.position;
            Vector3 bearing = PlanarGeometry.Flatten(target.GetFacade<IEntityTransformFacade>().Transform.position - pivot);
            if (bearing.sqrMagnitude <= Mathf.Epsilon) return true;
            // How far the target would move toward the ship if the hulls closed to contact.
            float bearingDistance = bearing.magnitude;
            Vector3 toContact = bearing / bearingDistance * Mathf.Max(0f, bearingDistance - contactDistance);

            IHardPointModel focusedHardPoint = _mainAttackData != null && _mainAttackData.IsFocused &&
                _mainAttackData.TargetEntity == target ? _mainAttackData.Units[0] : null;
            CollectFacingTargets(target, FacingHealth(target), _facingTargetPositions, _facingTargetUnits,
                focusedHardPoint);
            if (_facingTargetPositions.Count == 0) return true;

            // Main batteries share a forward sector: place each one where it sits with the bow turned at the target.
            // Every main battery whose arc covers the target bow-on must reach it, so the ship closes until the whole
            // forward battery fires. Mains that cannot bear bow-on, or would stay short even hull to hull, gain
            // nothing from closing in and are skipped. A ship already holding keeps holding while the mains that reach
            // carry at least half of the bearing main weight: one main dropping out at the range edge must not restart
            // the approach every tick.
            Quaternion bowOnTarget = Quaternion.FromToRotation(PlanarGeometry.Flatten(_viewTransform.forward), bearing);
            ShipClass targetClass = target.Status.ShipClass;
            bool hasMainBattery = false;
            bool anyBearing = false;
            bool anyReach = false;
            int bearingWeight = 0;
            int reachingWeight = 0;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint mount = hardPoints[i];
                if (!mount.IsMainBattery || !mount.CanContributeToFacing(targetClass, _modifiers) ||
                    targetClass.IsStrikecraft() && IgnoresStrikecraft(mount)) continue;

                hasMainBattery = true;
                Transform mountTransform = mount.transform;
                Vector3 origin = pivot + bowOnTarget * (mountTransform.position - pivot);
                Quaternion parentRotation = bowOnTarget * mountTransform.parent.rotation;
                float range = mount.MaxAttackDistance * reachFactor;
                bool bears = false;
                bool reaches = false;
                bool reachesAtContact = false;
                for (int j = 0; j < _facingTargetPositions.Count; j++)
                {
                    Vector3 point = _facingTargetPositions[j];
                    bool inRange = PlanarGeometry.DistanceSquared(origin, point) <= range * range;
                    anyReach |= inRange;
                    if (!WeaponTargetSelector.TryCalculateAim(point, origin, parentRotation, float.PositiveInfinity,
                            mount.MinYaw, mount.MaxYaw, out _, out _)) continue;
                    bears = true;
                    reaches |= inRange;
                    reachesAtContact |= PlanarGeometry.DistanceSquared(origin, point - toContact) <= range * range;
                    if (reaches) break;
                }

                if (!bears || !reachesAtContact && !reaches) continue;
                anyBearing = true;
                if (!reaches && !isHolding) return false;
                bearingWeight += _facingWeights[i];
                if (reaches) reachingWeight += _facingWeights[i];
            }

            if (anyBearing) return reachingWeight * 2 >= bearingWeight;
            // No main battery bears bow-on: fall back to any main reaching the target.
            return !hasMainBattery || anyReach;
        }

        public bool TryGetHardPointApproach(TargetGroup target, out Vector3 offset)
        {
            offset = Vector3.zero;
            target.RefreshStaleUnits();
            ShipClass targetClass = target.TargetClass;
            float closestGap = float.PositiveInfinity;
            // Target points are read once: a capital pair is over a hundred mounts against as many points.
            _approachPoints.Clear();
            foreach (IHardPointModel point in target.Units)
                if (target.CanTarget(point)) _approachPoints.Add(point.Position);
            foreach (WeaponHardPoint weapon in hardPoints)
            {
                if (weapon.IsDestroyed || weapon.StrikecraftOnly || !weapon.CanEngage(targetClass)) continue;
                float range = weapon.MaxAttackDistance;
                Vector3 origin = weapon.transform.position;
                for (int i = 0; i < _approachPoints.Count; i++)
                {
                    Vector3 direction = _approachPoints[i] - origin;
                    direction.y = 0f;
                    float distanceSquared = direction.sqrMagnitude;
                    if (distanceSquared <= range * range)
                    {
                        offset = Vector3.zero;
                        return true;
                    }

                    float closestDistance = range + closestGap;
                    if (distanceSquared >= closestDistance * closestDistance) continue;
                    float distance = Mathf.Sqrt(distanceSquared);
                    closestGap = distance - range;
                    offset = direction * ((distance - range * HARD_POINT_APPROACH_RANGE_FACTOR) / distance);
                }
            }

            return closestGap < float.PositiveInfinity;
        }

        public bool CanUseSiegeApproach(IEntity target) =>
            (_attackerClass == ShipClass.BattleCruiser || _attackerClass == ShipClass.Dreadnought) &&
            target.TryGetFacade(out IStructureKindFacade structure) &&
            SiegeDamage.IsEligibleTarget(structure.Kind);

        public bool CanEngageMainWeapon(ShipClass targetClass, Vector3 position)
        {
            foreach (WeaponHardPoint weapon in hardPoints)
                if (!weapon.IsDestroyed && !weapon.StrikecraftOnly && weapon.CanEngage(targetClass) &&
                    PlanarGeometry.Distance(position, weapon.transform.position) <= weapon.MaxAttackDistance)
                    return true;
            return false;
        }

        public float GetFiringTurnAngle(IEntity target, Vector3 pivot, float? targetBearing = null)
        {
            if (_modifiers.IsIonDisabled || _modifiers.IsCloaked || target.IsCloaked()) return 0f;

            _facingSolver.Clear();
            IHardPointModel focusedHardPoint = _mainAttackData != null && _mainAttackData.IsFocused &&
                _mainAttackData.TargetEntity == target ? _mainAttackData.Units[0] : null;
            CollectFacingTargets(target, FacingHealth(target), _facingTargetPositions, _facingTargetUnits,
                focusedHardPoint);
            for (int i = 0; i < _facingTargetPositions.Count; i++)
                _facingSolver.AddTarget(_facingTargetPositions[i] - pivot);

            ShipClass targetClass = target.Status.ShipClass;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint mount = hardPoints[i];
                if (!mount.CanContributeToFacing(targetClass, _modifiers) ||
                    targetClass.IsStrikecraft() && IgnoresStrikecraft(mount)) continue;

                Transform mountTransform = mount.transform;
                _facingSolver.AddMount(mountTransform.position - pivot, mountTransform.parent.rotation,
                    mount.MaxAttackDistance, mount.MinYaw, mount.MaxYaw, _facingWeights[i], mount.IsMainBattery);
            }

            return _facingSolver.FindTurn(out _, targetBearing);
        }

        internal static void CollectFacingTargets(IEntity target, IHealthModelObserver health, List<Vector3> positions,
            List<IHardPointModel> units, IHardPointModel focusedHardPoint = null)
        {
            positions.Clear();
            if (health.IsDestroyed) return;
            if (focusedHardPoint != null && !focusedHardPoint.IsDestroyed)
            {
                positions.Add(focusedHardPoint.Position);
                return;
            }

            if (target.TryGetFacade(out IHardPointsFacade facade) && facade.HardPoints.Count > 0)
            {
                IReadOnlyList<IHardPointStatus> hardPoints = facade.HardPoints;
                bool hasLiveHardPoints = health.HasLiveHardPoints;
                for (int i = 0; i < hardPoints.Count; i++)
                {
                    IHardPointStatus point = hardPoints[i];
                    if (point.IsInstalled && (!point.IsDestroyed || !hasLiveHardPoints))
                        positions.Add(point.Position);
                }
                return;
            }

            health.CopyShipUnits(units);
            for (int i = 0; i < units.Count; i++) positions.Add(units[i].Position);
            units.Clear();
        }

        // One-entry cache: facing solves ask about the same target every tick (Q7 P18, no per-read facade scan).
        // Pooled entities keep their health observer, so the cached pair stays valid across respawns.
        private IHealthModelObserver FacingHealth(IEntity target)
        {
            if (!ReferenceEquals(target, _facingHealthEntity))
            {
                _facingHealthEntity = target;
                _facingHealth = target.Health();
            }
            return _facingHealth;
        }

        public void ResetTarget()
        {
            if (_followsHost) return;
            ApplyReset();
            if (TargetReset != null) TargetReset.Invoke();
        }

        private void ApplyReset()
        {
            TargetGroup previousMain = _mainAttackData;
            SetMainTarget(null, false);
            UnsubscribeIfUnused(previousMain);
            SwitchMainCandidates(null, false);
        }

        /// <summary>
        /// Gives the candidates the order a rebuild would: the main target's block, then the listed groups newest
        /// first. A main target change touches only the old and new main blocks; ships change targets on every
        /// order, and a full rebuild re-acquires every unit of every group in radar range.
        /// </summary>
        private void SwitchMainCandidates(TargetGroup newMain, bool isNewlyListed)
        {
            _targetVersion++;
            CancelWaits();
            if (_candidatesDirty) return;

            if (_hasMainBlock) RemoveFirstGroup();
            _hasMainBlock = false;
            if (newMain == null) return;
            // A newly listed main is the newest listed group, so a rebuild lists it first after the main block.
            if (isNewlyListed) PrependGroup(newMain);
            _hasMainBlock = PrependGroup(newMain);
        }

        private bool PrependGroup(TargetGroup group)
        {
            int first = _candidateCount;
            int groupCount = _candidateGroups.Count;
            AddCandidates(group);
            if (_candidateGroups.Count == groupCount) return false;

            for (int i = 0; i < first; i++) _candidateGroupIndices[i]++;
            for (int i = first; i < _candidateCount; i++) _candidateGroupIndices[i] = 0;
            _candidateGroups.RemoveAt(groupCount);
            _candidateGroups.Insert(0, group);
            MoveBlockToStart(_candidateSlots, 0, first, _candidateCount);
            MoveBlockToStart(_candidateGroupIndices, 0, first, _candidateCount);
            return true;
        }

        private void RemoveFirstGroup()
        {
            TargetSelectionCapture targets = _attackCoordinator.TargetUnits;
            int blockEnd = 0;
            while (blockEnd < _candidateCount && _candidateGroupIndices[blockEnd] == 0)
            {
                targets.Release(_candidateSlots[blockEnd]);
                blockEnd++;
            }

            int remaining = _candidateCount - blockEnd;
            Array.Copy(_candidateSlots, blockEnd, _candidateSlots, 0, remaining);
            Array.Copy(_candidateGroupIndices, blockEnd, _candidateGroupIndices, 0, remaining);
            for (int i = 0; i < remaining; i++) _candidateGroupIndices[i]--;
            _candidateCount = remaining;
            _candidateGroups.RemoveAt(0);
        }

        public void Tick()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.WeaponTick.Auto())
            {
#endif
            if (_isReleased)
                return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _attackRangeCircle.Draw(_viewTransform.position, AttackDistance);
#endif
            if (hardPoints == null || hardPoints.Count == 0)
                return;

            FireTurnedSalvos();
            if (Time.time >= _groupSortAt)
            {
                _groupSortAt = Time.time + GROUP_SORT_INTERVAL;
                SortListedGroupsByDistance();
                RefreshShipsNear();
            }

            for (int i = 0; i < hardPoints.Count; i++)
            {
                WeaponHardPoint weapon = hardPoints[i];
                if (!weapon.IsDestroyed && !weapon.IsBusy && weapon.CanStartSalvo && Time.time >= _retryAt[i])
                    _attackCoordinator.QueueTargetSelection(this, weapon);
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
        }

        internal int TargetVersion => _targetVersion;
        internal int CandidateCount => _candidateCount;
        internal int CandidateGroupCount => _candidateGroups.Count;
        internal int[] CandidateSlots => _candidateSlots;
        internal int[] CandidateGroupIndices => _candidateGroupIndices;
        internal byte[] GroupEligibility => _groupEligibility;

        /// <summary>Whether the last prepared eligibility marked any group doomed.</summary>
        internal bool HasDoomedCandidates { get; private set; }

        internal TargetGroup GetCandidateGroup(int index) => _candidateGroups[index];

        /// <summary>Readies this frame's candidates: rebuilds stale ones and decides each group's eligibility once.</summary>
        internal void PrepareTargetSelection(TargetSelectionCapture capture)
        {
            EnsureCandidates();
            HasDoomedCandidates = false;
            for (int i = 0; i < _candidateGroups.Count; i++)
            {
                TargetGroup group = _candidateGroups[i];
                bool canAcquire = capture.CanAcquire(group, _owner, _visionService, out bool isWreck);
                // A new wreck makes its destroyed hardpoints valid aim points again.
                if (isWreck && _liveGroupsAtRebuild.Contains(group))
                {
                    AttackSequenceDiagnostics.RecordTargetInvalidation();
                    InvalidateCandidates();
                }
                byte eligibility = !canAcquire ? WeaponTargetSelectionJob.GROUP_INELIGIBLE
                    : IsDoomed(group) ? WeaponTargetSelectionJob.GROUP_DOOMED
                    : WeaponTargetSelectionJob.GROUP_ELIGIBLE;
                if (eligibility == WeaponTargetSelectionJob.GROUP_DOOMED) HasDoomedCandidates = true;
                _groupEligibility[i] = eligibility;
            }
        }

        // An ordered target is never skipped: the player's or AI's explicit order wins over overkill avoidance.
        // Doomed groups are picked only when nothing else of the same preference is in reach; spread fire puts
        // crowded groups in that tier too.
        private bool IsDoomed(TargetGroup group) =>
            !ReferenceEquals(group, _mainAttackData) &&
            (_attackCoordinator.IsDoomed(group.TargetHealth) || _spreadsFire && IsCrowded(group));

        public void SetSpreadFire(bool spreads) => _spreadsFire = spreads;

        // More of this ship's live guns on the group than an even share over every enemy it tracks.
        private bool IsCrowded(TargetGroup group)
        {
            int liveGuns = 0;
            int onGroup = 0;
            for (int i = 0; i < hardPoints.Count; i++)
            {
                if (hardPoints[i].IsDestroyed) continue;
                liveGuns++;
                if (ReferenceEquals(_engagedGroups[i], group)) onGroup++;
            }

            int share = (liveGuns + _attackDataList.Count - 1) / Math.Max(1, _attackDataList.Count);
            return onGroup > Math.Max(1, share);
        }

        private bool TryFireWeapon(WeaponHardPoint weapon)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.WeaponTryFire.Auto())
            {
            long selectionStart = Stopwatch.GetTimestamp();
#endif
            Transform weaponTransform = weapon.transform;
            Vector3 origin = weaponTransform.position;
            Quaternion parentRotation = weaponTransform.parent == null
                ? Quaternion.identity : weaponTransform.parent.rotation;
            EnsureCandidates();
            _targetPositions.Clear();
            TargetSelectionCapture targets = _attackCoordinator.TargetUnits;

            // Preferred targets first, the main target first among them; the rest only when none is in reach.
            // The first group with a hardpoint in reach is the target; its nearest reachable hardpoint is hit.
            TargetPreference preference = GetSelectionPreference(weapon);
            // Rare serial path: doomed groups are checked live, so the fallback passes are always available.
            int passes = WeaponTargetSelectionJob.GetPassCount((int)preference, true);
            TargetGroup bestGroup = null;
            IHardPointModel bestUnit = null;
            float bestDistanceSquared = float.PositiveInfinity;
            for (int pass = 0; pass < passes && bestUnit == null; pass++)
            for (int i = 0; i < _candidateCount; i++)
            {
                TargetGroup group = _candidateGroups[_candidateGroupIndices[i]];
                // A group's candidates are contiguous, so leaving the chosen group ends the search.
                if (bestUnit != null && !ReferenceEquals(group, bestGroup)) break;
                if (!WeaponTargetSelectionJob.MatchesPreference(pass, true, preference.Prefers(group.TargetClass)))
                    continue;
                IHardPointModel unit = targets.GetUnit(_candidateSlots[i]);
                if (!CanAcquire(group)) continue;
                byte eligibility = IsDoomed(group)
                    ? WeaponTargetSelectionJob.GROUP_DOOMED
                    : WeaponTargetSelectionJob.GROUP_ELIGIBLE;
                if (!WeaponTargetSelectionJob.MatchesDoomedTier(pass, true, eligibility)) continue;
                if (!group.CanTarget(unit)) continue;

                if (!CanEngage(weapon, group.TargetClass)) continue;

                AttackSequenceDiagnostics.RecordCandidateVisit();
                Vector3 position = GetTargetPosition(_targetPositions, unit);
                bool canAttack = WeaponTargetSelector.TryCalculateAim(position, origin, parentRotation,
                    weapon.MaxAttackDistance, weapon.MinYaw, weapon.MaxYaw,
                    out _, out _);

                if (!canAttack) continue;
                float dx = position.x - origin.x;
                float dz = position.z - origin.z;
                float distanceSquared = dx * dx + dz * dz;
                if (distanceSquared >= bestDistanceSquared) continue;
                bestGroup = group;
                bestUnit = unit;
                bestDistanceSquared = distanceSquared;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            AttackSequenceDiagnostics.RecordTargetSelectionTime(selectionStart);
#endif
            if (bestUnit == null) return false;
            Engage(weapon, bestGroup, bestUnit);
            return true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
        }

        internal void CommitTargetSelection(WeaponHardPoint weapon, int targetVersion,
            WeaponTargetSelectionJob.Result result, TargetGroup group, IHardPointModel unit, int generation)
        {
            if (_isReleased || weapon.IsDestroyed || weapon.IsBusy || _modifiers.IsCloaked) return;

            // Ship positions in the selection batch may be a few batches old, so the pick is re-aimed live.
            if (_targetVersion != targetVersion || result.CandidateIndex >= 0 &&
                (!CanAcquire(group) || !CanEngage(weapon, group.TargetClass) || !IsTargetValid(group, unit) || unit.Generation != generation ||
                 !HasFiringSolution(weapon, unit.Position)))
            {
                AttackSequenceDiagnostics.RecordTargetSelectionFallback(_targetVersion != targetVersion
                    ? WeaponTargetSelectionJob.FALLBACK_TARGET_VERSION
                    : WeaponTargetSelectionJob.FALLBACK_INVALID_CANDIDATE);
                CommitTargetSelectionSerial(weapon);
                return;
            }

            if (result.CandidateIndex < 0)
            {
                DelayRetry(weapon);
                return;
            }

            Engage(weapon, group, unit);
        }

        // A turret turns to the target first; the salvo starts once the mount points at it.
        private void Engage(WeaponHardPoint weapon, TargetGroup group, IHardPointModel unit)
        {
            float turnSeconds = weapon.TurnTowards(unit.Position);
            if (turnSeconds <= 0f)
            {
                AttackOrDelay(weapon, group, unit);
                return;
            }

            _turningSalvos.Add(new PendingSalvo
            {
                HardPoint = weapon,
                Group = group,
                Unit = unit,
                TargetGeneration = unit.Generation,
                FireTime = Time.time + turnSeconds
            });
        }

        // The target is checked again when the turn ends: it may have died, hidden or left range meanwhile.
        private void FireTurnedSalvos()
        {
            for (int i = _turningSalvos.Count - 1; i >= 0; i--)
            {
                PendingSalvo salvo = _turningSalvos[i];
                if (Time.time < salvo.FireTime) continue;
                _turningSalvos.RemoveAt(i);
                WeaponHardPoint weapon = salvo.HardPoint;
                if (weapon.IsDestroyed || _modifiers.IsCloaked || !CanAcquire(salvo.Group) ||
                    !CanEngage(weapon, salvo.Group.TargetClass) || salvo.Unit.Generation != salvo.TargetGeneration ||
                    !IsTargetValid(salvo.Group, salvo.Unit) || !HasFiringSolution(weapon, salvo.Unit.Position))
                    continue;
                AttackOrDelay(weapon, salvo.Group, salvo.Unit);
            }
        }

        // A mount that could not start waits before selecting a target again, instead of re-running target selection
        // every frame.
        private void AttackOrDelay(WeaponHardPoint weapon, TargetGroup group, IHardPointModel unit)
        {
            weapon.Attack(group, unit);
            int index = hardPoints.IndexOf(weapon);
            if (weapon.IsBusy)
            {
                _engagedGroups[index] = group;
                return;
            }
            _retryAt[index] =
                Time.time + UnityEngine.Random.Range(MIN_RETRY_INTERVAL, MAX_RETRY_INTERVAL);
        }

        private static bool HasFiringSolution(WeaponHardPoint weapon, Vector3 target)
        {
            Transform weaponTransform = weapon.transform;
            Quaternion parentRotation = weaponTransform.parent == null
                ? Quaternion.identity : weaponTransform.parent.rotation;
            return WeaponTargetSelector.TryCalculateAim(target, weaponTransform.position, parentRotation,
                weapon.MaxAttackDistance, weapon.MinYaw, weapon.MaxYaw, out _, out _);
        }

        internal void CommitTargetSelectionSerial(WeaponHardPoint weapon)
        {
            if (_isReleased || weapon.IsDestroyed || weapon.IsBusy || _modifiers.IsCloaked) return;
            if (!TryFireWeapon(weapon)) DelayRetry(weapon);
        }

        private void DelayRetry(WeaponHardPoint weapon)
        {
            _retryAt[hardPoints.IndexOf(weapon)] =
                Time.time + UnityEngine.Random.Range(MIN_RETRY_INTERVAL, MAX_RETRY_INTERVAL);
        }

        private void Subscribe(TargetGroup group)
        {
            if (!_subscribedGroups.Add(group)) return;
            group.Destroyed += OnGroupDestroyed;
        }

        private void UnsubscribeIfUnused(TargetGroup group)
        {
            if (group == null || ReferenceEquals(group, _mainAttackData) || _attackDataList.Contains(group)) return;
            if (!_subscribedGroups.Remove(group)) return;
            group.Destroyed -= OnGroupDestroyed;
        }

        // The version changes immediately so selections captured before the change fall back at commit.
        private void InvalidateCandidates()
        {
            _targetVersion++;
            _candidatesDirty = true;
            CancelWaits();
        }

        private void CancelWaits()
        {
            // Idle mounts start spread out instead of in one frame; a reloading mount still fires as its reload ends.
            for (int i = 0; i < _retryAt.Length; i++)
                _retryAt[i] = hardPoints[i].IsBusy ? 0f : Time.time + UnityEngine.Random.Range(0f, OPENING_SPREAD);
        }

        // Pooled targets (squadrons) report IsDestroyed false again after a respawn, so their dead groups leave the
        // list now; a stale group would otherwise match the new life by source and block its detection.
        private void OnGroupDestroyed()
        {
            for (int i = _attackDataList.Count - 1; i >= 0; i--)
            {
                TargetGroup group = _attackDataList[i];
                if (!group.IsDestroyed) continue;
                _attackDataList.RemoveAt(i);
                UnsubscribeIfUnused(group);
                AttackSequenceDiagnostics.RecordTargetInvalidation();
            }

            _destroyedGroups++;
            if (_destroyedGroups * 2 >= _candidateGroups.Count) InvalidateCandidates();
        }

        /// <summary>
        /// A new contact joins the candidates without rebuilding the others. It ranks right after the main target,
        /// where a rebuild would place the newest group.
        /// </summary>
        private void AddGroupCandidates(TargetGroup group)
        {
            _targetVersion++;
            CancelWaits();
            if (_candidatesDirty) return;

            int insertGroup = _hasMainBlock ? 1 : 0;
            int insertAt = 0;
            while (insertAt < _candidateCount && _candidateGroupIndices[insertAt] < insertGroup) insertAt++;
            int first = _candidateCount;
            AddCandidates(group);
            if (_candidateCount == first) return;

            for (int i = 0; i < first; i++)
                if (_candidateGroupIndices[i] >= insertGroup) _candidateGroupIndices[i]++;
            for (int i = first; i < _candidateCount; i++) _candidateGroupIndices[i] = insertGroup;
            _candidateGroups.RemoveAt(_candidateGroups.Count - 1);
            _candidateGroups.Insert(insertGroup, group);
            MoveBlockToStart(_candidateSlots, insertAt, first, _candidateCount);
            MoveBlockToStart(_candidateGroupIndices, insertAt, first, _candidateCount);
        }

        /// <summary>
        /// Orders the listed groups nearest first behind the main target's block, so a ship without orders fires at
        /// its closest enemy. Candidates keep their slots; only their order changes, so no target is re-acquired.
        /// </summary>
        private void SortListedGroupsByDistance()
        {
            if (_candidatesDirty) return;
            int firstListed = _hasMainBlock ? 1 : 0;
            int groupCount = _candidateGroups.Count;
            if (groupCount - firstListed < 2) return;

            Vector3 origin = _viewTransform.position;
            _sortedGroups.Clear();
            _groupDistances.Clear();
            bool sorted = true;
            for (int g = firstListed; g < groupCount; g++)
            {
                TargetGroup group = _candidateGroups[g];
                // Destroyed groups wait for a lazy rebuild and their transforms may already be gone: sort them last.
                float distance = float.PositiveInfinity;
                if (!group.IsDestroyed)
                {
                    Vector3 offset = group.TargetEntity.GetFacade<IEntityTransformFacade>().Transform.position - origin;
                    // Planar, like weapon range: ships on different height tiers sort by map distance.
                    distance = offset.x * offset.x + offset.z * offset.z;
                }
                // Insertion sort: groups are few and usually still in order from the last sort.
                int at = _groupDistances.Count;
                while (at > 0 && _groupDistances[at - 1] > distance) at--;
                if (at != _groupDistances.Count) sorted = false;
                _groupDistances.Insert(at, distance);
                _sortedGroups.Insert(at, group);
            }

            if (sorted) return;

            if (_groupStarts.Length < groupCount)
            {
                Array.Resize(ref _groupStarts, groupCount * 2);
                Array.Resize(ref _groupCounts, groupCount * 2);
            }
            Array.Clear(_groupCounts, 0, groupCount);
            for (int i = _candidateCount - 1; i >= 0; i--)
            {
                _groupStarts[_candidateGroupIndices[i]] = i;
                _groupCounts[_candidateGroupIndices[i]]++;
            }

            if (_sortSlots.Length < _candidateCount)
            {
                Array.Resize(ref _sortSlots, _candidateSlots.Length);
                Array.Resize(ref _sortGroupIndices, _candidateSlots.Length);
            }

            int write = firstListed == 1 ? _groupCounts[0] : 0;
            Array.Copy(_candidateSlots, _sortSlots, write);
            Array.Copy(_candidateGroupIndices, _sortGroupIndices, write);
            for (int s = 0; s < _sortedGroups.Count; s++)
            {
                int oldIndex = _candidateGroups.IndexOf(_sortedGroups[s], firstListed);
                int newIndex = firstListed + s;
                Array.Copy(_candidateSlots, _groupStarts[oldIndex], _sortSlots, write, _groupCounts[oldIndex]);
                for (int i = 0; i < _groupCounts[oldIndex]; i++) _sortGroupIndices[write + i] = newIndex;
                write += _groupCounts[oldIndex];
            }

            (_candidateSlots, _sortSlots) = (_sortSlots, _candidateSlots);
            (_candidateGroupIndices, _sortGroupIndices) = (_sortGroupIndices, _candidateGroupIndices);
            for (int s = 0; s < _sortedGroups.Count; s++) _candidateGroups[firstListed + s] = _sortedGroups[s];
            // Selections captured against the old order fall back at commit.
            _targetVersion++;
        }

        // Moves values[middle..end) in front of values[start..middle).
        private static void MoveBlockToStart(int[] values, int start, int middle, int end)
        {
            Array.Reverse(values, start, middle - start);
            Array.Reverse(values, middle, end - middle);
            Array.Reverse(values, start, end - start);
        }

        private void EnsureCandidates()
        {
            if (!_candidatesDirty) return;
            _candidatesDirty = false;
            RebuildCandidates();
        }

        private void RebuildCandidates()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.WeaponRebuildCandidates.Auto())
            {
            long rebuildStart = Stopwatch.GetTimestamp();
#endif
            _targetVersion++;
            _destroyedGroups = 0;
            _liveGroupsAtRebuild.Clear();
            ReleaseCandidates();
            if (_mainAttackData != null)
            {
                if (_mainAttackData.IsDestroyed)
                {
                    TargetGroup destroyedMain = _mainAttackData;
                    SetMainTarget(null, false);
                    UnsubscribeIfUnused(destroyedMain);
                    AttackSequenceDiagnostics.RecordTargetInvalidation();
                }
                else
                {
                    AddCandidates(_mainAttackData);
                    _hasMainBlock = _candidateGroups.Count > 0;
                }
            }

            for (int i = _attackDataList.Count - 1; i >= 0; i--)
            {
                TargetGroup group = _attackDataList[i];
                if (group.IsDestroyed)
                {
                    _attackDataList.RemoveAt(i);
                    UnsubscribeIfUnused(group);
                    AttackSequenceDiagnostics.RecordTargetInvalidation();
                    continue;
                }

                AddCandidates(group);
            }

            SortListedGroupsByDistance();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            AttackSequenceDiagnostics.RecordCandidateRebuildTime(rebuildStart);
            }
#endif
        }

        private void AddCandidates(TargetGroup group)
        {
            group.RefreshStaleUnits();
            if (group.TargetHealth.HasLiveHardPoints) _liveGroupsAtRebuild.Add(group);
            TargetSelectionCapture targets = _attackCoordinator.TargetUnits;
            int groupIndex = _candidateGroups.Count;
            int firstCandidate = _candidateCount;
            List<IHardPointModel> units = group.Units;
            for (int i = 0; i < units.Count; i++)
            {
                IHardPointModel unit = units[i];
                if (!group.CanTarget(unit)) continue;
                if (_candidateCount == _candidateSlots.Length)
                {
                    Array.Resize(ref _candidateSlots, _candidateCount * 2);
                    Array.Resize(ref _candidateGroupIndices, _candidateCount * 2);
                }
                _candidateSlots[_candidateCount] = targets.Acquire(unit, group.TargetHealth);
                _candidateGroupIndices[_candidateCount] = groupIndex;
                _candidateCount++;
            }

            if (_candidateCount == firstCandidate) return;
            _candidateGroups.Add(group);
            if (_groupEligibility.Length < _candidateGroups.Count)
                Array.Resize(ref _groupEligibility, _groupEligibility.Length * 2);
        }

        private void ReleaseCandidates()
        {
            TargetSelectionCapture targets = _attackCoordinator.TargetUnits;
            for (int i = 0; i < _candidateCount; i++) targets.Release(_candidateSlots[i]);
            _candidateCount = 0;
            _candidateGroups.Clear();
            _hasMainBlock = false;
        }

        // Destroyed groups stay listed until the next rebuild; they no longer count as targets.
        public bool HasTarget(IDamageableFacade healthFacade)
        {
            for (int i = 0; i < _attackDataList.Count; i++)
                if (!_attackDataList[i].IsDestroyed && _attackDataList[i].IsFrom(healthFacade)) return true;
            return false;
        }

        private bool HasSameSource(TargetGroup attackData)
        {
            for (int i = 0; i < _attackDataList.Count; i++)
                if (!_attackDataList[i].IsDestroyed && attackData.SameSource(_attackDataList[i])) return true;
            return false;
        }

        private static Vector3 GetTargetPosition(Dictionary<IHardPointModel, Vector3> positions, IHardPointModel unit)
        {
            if (positions.TryGetValue(unit, out Vector3 position)) return position;
            position = unit.Position;
            positions.Add(unit, position);
            AttackSequenceDiagnostics.RecordTargetSnapshot();
            return position;
        }

        public float GetHitChance(TargetGroup attackData, WeaponProfile profile) =>
            Model.GetHitChance(profile.DamageType, attackData.TargetClass,
                profile.GetAccuracyBias(attackData.TargetClass) * _modifiers.AccuracyMultiplier);

        public void ApplyDamage(TargetGroup attackData, IHardPointModel hardPointModel, WeaponProfile profile, float attackDelay,
            float damageDuration, IncomingMissile missile)
        {
            // Shots of a salvo whose hardpoint died after the salvo began still deal damage.
            if (_isReleased || attackData.IsDestroyed || !attackData.Contains(hardPointModel)) return;
            IEntity target = attackData.TargetEntity;
            float damage = profile.Damage * profile.GetDamageBias(attackData.TargetClass) *
                           _modifiers.GetDamageMultiplier(target) *
                           _damageMatrix.GetFactionDamageMultiplier(_damageFaction, profile.DamageType) *
                           BomberTorpedoDamage.GetMultiplier(_attackerClass, profile.Family, attackData.TargetClass);
            if (SiegeDamage.HasSiegeBonus(_attackerClass) &&
                target.TryGetFacade(out IStructureKindFacade structure))
                damage *= SiegeDamage.GetMultiplier(_attackerClass, structure.Kind);
            int ticks = Mathf.Max(1, Mathf.CeilToInt(damageDuration / DAMAGE_TICK_INTERVAL));
            float expectedLoss = EstimateLoss(attackData, hardPointModel, damage, profile.DamageType) / ticks;
            for (int i = 0; i < ticks; i++)
            {
                _attackCoordinator.ScheduleImpact(this, attackData, hardPointModel, damage / ticks, profile.DamageType,
                    attackDelay + damageDuration * i / ticks, missile, expectedLoss);
            }
        }

        public bool CommitImpact(TargetGroup attackData, IHardPointModel hardPointModel, float damage,
            DamageType damageType, int targetId)
        {
            // A hardpoint destroyed mid-flight still takes the hit; the health model spreads it over the live ones.
            if (hardPointModel.Id != targetId || attackData.IsDestroyed || !attackData.Contains(hardPointModel) ||
                !attackData.CanStillHit(hardPointModel))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (attackData.IsDestroyed || !attackData.CanStillHit(hardPointModel))
                    BattleTelemetry.RecordWastedImpact(_faction, _telemetryName, damageType,
                        _playerRoster.Get(attackData.TargetEntity.Owner).Faction, GetTelemetryTarget(attackData), damage);
#endif
                return false;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            IHealthModelObserver target = attackData.TargetHealth;
            float shields = target.Shields, hull = target.Hull;
#endif
            attackData.ApplyDamage(damage, damageType, targetId);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BattleTelemetry.RecordImpact(_faction, _telemetryName, damageType, _modifiers.HullMultiplier > 1f,
                _playerRoster.Get(attackData.TargetEntity.Owner).Faction, GetTelemetryTarget(attackData),
                damage, shields - target.Shields, hull - target.Hull, target.IsDestroyed);
            if (attackData.TargetClass == ShipClass.Dreadnought)
                BattleTelemetry.RecordDreadnoughtHit(attackData.TargetEntity.Id, GetTelemetryTarget(attackData),
                    _telemetryName, damageType, damage, shields - target.Shields, hull - target.Hull, target.Shields,
                    target.Hull);
#endif
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static string GetTelemetryTarget(TargetGroup attackData) =>
            attackData.TargetEntity.TryGetFacade(out IUnitTypeFacade type) ? type.UnitTypeId.ToString() : "Structure";
#endif

        // Expected shield plus hull loss of one hit on a ship, so targets already receiving a killing volley can be
        // skipped. Mirrors HealthModel.ApplyDamage: damage taken modifier, shield overflow, hardpoint hull multiplier.
        // Strikecraft are never tracked: their damage spreads over many small members.
        private float EstimateLoss(TargetGroup attackData, IHardPointModel hardPointModel, float damage,
            DamageType damageType)
        {
            if (attackData.TargetClass.IsStrikecraft()) return 0f;
            IHealthModelObserver target = attackData.TargetHealth;
            damage *= attackData.TargetEntity.GetFacade<ICombatModifiersFacade>().Modifiers.DamageTakenMultiplier;
            float shieldLoss = 0f;
            if (target.HasShields && !target.IsLostShieldGenerator && !_damageMatrix.IsShieldPiercing(damageType))
            {
                float shieldMultiplier = _damageMatrix.GetShipShieldMultiplier(damageType);
                float shieldDamage = damage * shieldMultiplier;
                if (shieldDamage <= target.Shields) return shieldDamage;
                shieldLoss = target.Shields;
                damage = (shieldDamage - target.Shields) / shieldMultiplier;
            }

            return shieldLoss + damage * _damageMatrix.GetDamageMultiplier(damageType, attackData.TargetClass) *
                GetHullDamageMultiplier(target, hardPointModel);
        }

        // A live installed hardpoint scales hull damage; hits spread from a dead one take the hull share; a locked one counts at 1.
        private static float GetHullDamageMultiplier(IHealthModelObserver target, IHardPointModel hardPointModel)
        {
            IReadOnlyList<IReadOnlyHardPointModel> hardPoints = target.HardPointModels;
            if (hardPoints.Count == 0) return 1f;
            IReadOnlyHardPointModel hardPoint = hardPoints[hardPointModel.Id];
            if (hardPoint.IsInstalled && !hardPoint.IsDestroyed) return hardPoint.HullDamageMultiplier;
            return hardPoint.IsDestroyed && target.HasLiveHardPoints ? HealthModel.DEAD_HARDPOINT_HULL_SHARE : 1f;
        }

        private static bool IsTargetValid(TargetGroup attackData, IHardPointModel hardPointModel) =>
            attackData.CanTarget(hardPointModel) && attackData.Contains(hardPointModel);

        private struct PendingSalvo
        {
            public WeaponHardPoint HardPoint;
            public TargetGroup Group;
            public IHardPointModel Unit;
            public int TargetGeneration;
            public float FireTime;
        }
    }
}
