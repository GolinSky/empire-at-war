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
        [Tooltip("This unit's own bolt color per weapon family, whoever owns it. Families not listed keep the weapon or faction color.")]
        [SerializeField] private FamilyBoltColor[] boltColors = Array.Empty<FamilyBoltColor>();
        private CombatAttackCoordinator _attackCoordinator;
        private CombatModifiers _modifiers;
        private WeaponsData _weaponsData;
        private float _warheadDamageMultiplier = 1f;
        private float _warheadReloadMultiplier = 1f;
        private float _unitDamageMultiplier = 1f;
        private DamageMatrixData _damageMatrix;
        private IncomingMissileRegistry _missiles;
        private DebugRangeCircleFactory _rangeCircleFactory;
        private ImpactEffects _impactPresenter;
        private ShotPoolPrewarmer _poolPrewarmer;
        private ArtilleryCapability _artillery;
        private ITargetGroupFactory _targetGroupFactory;
        private WeaponBlast _weaponBlast;
        // The mounted weapon with area damage; null for almost every unit. A unit mounts at most one such weapon type.
        private WeaponProfile _blastProfile;
        private readonly WeaponTargets _targets = new WeaponTargets();
        private readonly WeaponCandidateTable _candidates = new WeaponCandidateTable();
        private readonly WeaponReach _reach = new WeaponReach();
        // One delegate for every group subscription, created on first use (tests build the component without Initialize).
        private Action _groupDestroyedHandler;
        private readonly Dictionary<IHardPointTarget, Vector3> _targetPositions = new Dictionary<IHardPointTarget, Vector3>();
        private Transform _viewTransform;
        private float _groupSortAt;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private DebugRangeCircle _attackRangeCircle;
#endif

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

        internal WeaponTargets Targets => _targets;

        internal WeaponCandidateTable Candidates => _candidates;

        internal WeaponReach Reach => _reach;

        private Action GroupDestroyedHandler => _groupDestroyedHandler ??= OnGroupDestroyed;

        [Inject]
        private void Construct(WeaponModel model, ISelectionModelObserver selection,
            CombatAttackCoordinator attackCoordinator, CombatModifiers modifiers, WeaponsData weaponsData,
            DamageMatrixData damageMatrix, DebugRangeCircleFactory rangeCircleFactory, IncomingMissileRegistry missiles,
            IVisionService visionService, IPlayerRoster playerRoster, PlayerId owner,
            ImpactEffects impactPresenter, ShotPoolPrewarmer poolPrewarmer,
            [Key(EntityBindType.ViewTransform)] Transform viewTransform, IMatchSession session,
            ShipClass attackerClass, long entityId, ITargetGroupFactory targetGroupFactory, WeaponBlast weaponBlast)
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
            _targetGroupFactory = targetGroupFactory;
            _weaponBlast = weaponBlast;
        }

        public void ConfigureWarheads(float damageMultiplier, float reloadMultiplier)
        {
            _warheadDamageMultiplier = damageMultiplier;
            _warheadReloadMultiplier = reloadMultiplier;
        }

        public void ConfigureUnitFaction(FactionType faction) => _unitFaction = faction;

        /// <summary>The profile in this unit's own bolt color, or unchanged when the unit sets none for its family.</summary>
        public WeaponProfile WithUnitBoltColor(WeaponProfile profile)
        {
            foreach (FamilyBoltColor entry in boltColors)
            {
                if (entry.Family == profile.Family)
                {
                    return profile.WithColor(entry.Color);
                }
            }

            return profile;
        }

        public void ConfigureDamageMultiplier(float multiplier) => _unitDamageMultiplier = multiplier;

        public void ConfigureArtillery(bool enabled) =>
            _artillery = enabled ? new ArtilleryCapability() : null;

        public void Initialize()
        {
            _isInitialized = true;
            _retryAt = new float[hardPoints.Count];
            _reach.AllocateFacingWeights(hardPoints.Count);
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
                WeaponProfile profile = WithUnitBoltColor(_weaponsData.GetProfile(hardPoint.WeaponType, boltFaction))
                    .WithRangeMultiplier(rangeMultiplier)
                    .WithWarheadMultipliers(_warheadDamageMultiplier, _warheadReloadMultiplier)
                    .WithDamageMultiplier(_unitDamageMultiplier);
                profiles.Add(profile);
                if (profile.BlastDamage > 0f) _blastProfile = profile;
                _reach.SetFacingWeight(i, profile.DamagePerSecond);
                hardPoint.SetData(profile, profile.Range, _damageMatrix.MissSpread,
                    this, _attackCoordinator, _modifiers, _impactPresenter, _missiles, _poolPrewarmer,
                    _attackerClass.IsStrikecraft());
                hardPoint.PrepareEffects();
                hardPoint.ShotEmitted += OnShotEmitted;
                hardPoint.MainBatterySalvoStarted += OnMainBatterySalvoStarted;
                hardPoint.AttackEmitted += OnAttackEmitted;
                if (_artillery != null)
                    _artillery.RegisterMount(hardPoint, profile.IsLauncher, _viewTransform.position);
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
            _targets.SpreadsFire = false;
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

            _targets.UnsubscribeAll(GroupDestroyedHandler);
            _candidates.ClearLiveGroups();
            _candidates.ClearDirty();
            ReleaseCandidates();
            _reach.Dispose();
            _targetPositions.Clear();
            _turningSalvos.Clear();
            _targets.Listed.Clear();
            _targets.SetMainTarget(null, false);
            _targets.ShipsNear = false;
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

        public void AddBaseTarget(IEntity enemy)
        {
            if (enemy.Status.IsDestroyed || !enemy.Status.HasUnits) return;
            AddTarget(_targetGroupFactory.ConstructData(enemy), AttackType.Base);
        }

        public void AddReplicaTarget(TargetGroup attackData, AttackType attackType) =>
            ApplyTarget(attackData, attackType);

        public void ResetReplicaTarget() => ApplyReset();

        public bool RemoveTargetsOf(long entityId, out AttackType? mainType)
        {
            TargetGroup main = _targets.Main;
            bool wasMain = main != null && main.TargetEntity.Id == entityId;
            mainType = wasMain ? _targets.IsMainOrdered ? AttackType.OrderedTarget : AttackType.MainTarget : (AttackType?)null;
            if (wasMain)
            {
                _targets.SetMainTarget(null, false);
            }
            bool removed = wasMain;
            List<TargetGroup> listed = _targets.Listed;
            for (int i = listed.Count - 1; i >= 0; i--)
            {
                TargetGroup group = listed[i];
                if (group.TargetEntity.Id != entityId) continue;
                listed.RemoveAt(i);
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
                    if (_targets.HasSameSource(attackData))
                    {
                        return;
                    }

                    _targets.Listed.Add(attackData);
                    Subscribe(attackData);
                    AddGroupCandidates(attackData);
                    break;
                }
                case AttackType.MainTarget:
                case AttackType.OrderedTarget:
                {
                    TargetGroup previousMain = _targets.Main;
                    _targets.SetMainTarget(attackData, attackType == AttackType.OrderedTarget);
                    Subscribe(attackData);

                    bool isListed = !_targets.HasSameSource(attackData);
                    if (isListed)
                    {
                        _targets.Listed.Add(attackData);
                    }

                    UnsubscribeIfUnused(previousMain);
                    SwitchMainCandidates(attackData, isListed);
                    break;
                }
            }
        }

        private bool CanAcquire(TargetGroup group) =>
            !group.IsDestroyed && group.CanAcquireTarget && _visionService.IsVisible(_owner, group.TargetEntity);

        /// <inheritdoc cref="WeaponTargets.IgnoresStrikecraft"/>
        internal bool IgnoresStrikecraft(WeaponHardPoint weapon) => _targets.IgnoresStrikecraft(weapon);

        /// <inheritdoc cref="WeaponTargets.GetSelectionPreference"/>
        internal TargetPreference GetSelectionPreference(WeaponHardPoint weapon) =>
            _targets.GetSelectionPreference(weapon);

        private bool CanEngage(WeaponHardPoint weapon, ShipClass targetClass) => _targets.CanEngage(weapon, targetClass);

        /// <summary>
        /// Updates whether a visible hostile ship is within <see cref="SHIP_CONTACT_RANGE_FACTOR"/> of the weapon
        /// range. A change re-runs target selection. Main target changes re-run it on their own.
        /// </summary>
        private void RefreshShipsNear()
        {
            bool near = HasShipNear();
            if (near == _targets.ShipsNear) return;
            _targets.ShipsNear = near;
            // Picks captured under the old rule fall back at commit; waiting mounts select again now.
            _candidates.Bump();
            CancelWaits();
        }

        private bool HasShipNear()
        {
            float range = AttackDistance * SHIP_CONTACT_RANGE_FACTOR;
            float rangeSquared = range * range;
            Vector3 origin = _viewTransform.position;
            List<TargetGroup> listed = _targets.Listed;
            for (int i = 0; i < listed.Count; i++)
            {
                TargetGroup group = listed[i];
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
            _reach.GetEngagementRange(Model, _modifiers, targetClass);

        public bool HasEnoughRange(float distance, float contactDistance, ShipClass targetClass) =>
            _reach.HasEnoughRange(Model, _modifiers, distance, contactDistance, targetClass);

        public bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass) =>
            _reach.IsWithinReach(Model, _modifiers, distance, contactDistance, targetClass);

        public bool TryGetHardPointApproach(TargetGroup target, out Vector3 offset) =>
            _reach.TryGetHardPointApproach(target, hardPoints, out offset);

        public bool CanUseSiegeApproach(IEntity target) => _reach.CanUseSiegeApproach(_attackerClass, target);

        public bool CanEngageMainWeapon(ShipClass targetClass, Vector3 position) =>
            _reach.CanEngageMainWeapon(hardPoints, targetClass, position);

        public float GetFiringTurnAngle(IEntity target, Vector3 pivot, float? targetBearing = null,
            float? preferredTurn = null) =>
            _reach.GetFiringTurnAngle(target, pivot, targetBearing, preferredTurn, hardPoints, _modifiers, _targets);

        public string DescribeLastFacingSolve() => _reach.DescribeLastFacingSolve();

        public void ResetTarget()
        {
            if (_followsHost) return;
            ApplyReset();
            if (TargetReset != null) TargetReset.Invoke();
        }

        private void ApplyReset()
        {
            TargetGroup previousMain = _targets.Main;
            _targets.SetMainTarget(null, false);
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
            _candidates.Bump();
            CancelWaits();
            if (_candidates.IsDirty) return;

            if (_candidates.HasMainBlock) _candidates.RemoveFirst(_attackCoordinator.TargetUnits);
            _candidates.HasMainBlock = false;
            if (newMain == null) return;
            // A newly listed main is the newest listed group, so a rebuild lists it first after the main block.
            if (isNewlyListed) _candidates.Prepend(newMain, _attackCoordinator.TargetUnits);
            _candidates.HasMainBlock = _candidates.Prepend(newMain, _attackCoordinator.TargetUnits);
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

        internal int TargetVersion => _candidates.Version;
        internal int CandidateCount => _candidates.Count;
        internal int CandidateGroupCount => _candidates.Groups.Count;
        // Read through on every call: a distance sort swaps the table's arrays.
        internal int[] CandidateSlots => _candidates.Slots;
        internal int[] CandidateGroupIndices => _candidates.GroupIndices;
        internal byte[] GroupEligibility => _candidates.Eligibility;

        /// <summary>Whether the last prepared eligibility marked any group doomed.</summary>
        internal bool HasDoomedCandidates { get; private set; }

        internal TargetGroup GetCandidateGroup(int index) => _candidates.Groups[index];

        /// <summary>Readies this frame's candidates: rebuilds stale ones and decides each group's eligibility once.</summary>
        internal void PrepareTargetSelection(TargetSelectionCapture capture)
        {
            EnsureCandidates();
            HasDoomedCandidates = false;
            List<TargetGroup> groups = _candidates.Groups;
            for (int i = 0; i < groups.Count; i++)
            {
                TargetGroup group = groups[i];
                bool canAcquire = capture.CanAcquire(group, _owner, _visionService, out bool isWreck);
                // A new wreck makes its destroyed hardpoints valid aim points again.
                if (isWreck && _candidates.WasLiveAtRebuild(group))
                {
                    AttackSequenceDiagnostics.RecordTargetInvalidation();
                    InvalidateCandidates();
                }
                byte eligibility = !canAcquire ? WeaponTargetSelectionJob.GROUP_INELIGIBLE
                    : IsDoomed(group) ? WeaponTargetSelectionJob.GROUP_DOOMED
                    : WeaponTargetSelectionJob.GROUP_ELIGIBLE;
                if (eligibility == WeaponTargetSelectionJob.GROUP_DOOMED) HasDoomedCandidates = true;
                _candidates.Eligibility[i] = eligibility;
            }
        }

        // An ordered target is never skipped: the player's or AI's explicit order wins over overkill avoidance.
        // Doomed groups are picked only when nothing else of the same preference is in reach; spread fire puts
        // crowded groups in that tier too.
        private bool IsDoomed(TargetGroup group) =>
            !ReferenceEquals(group, _targets.Main) &&
            (_attackCoordinator.IsDoomed(group.TargetHealth) || _targets.SpreadsFire && IsCrowded(group));

        public void SetSpreadFire(bool spreads) => _targets.SpreadsFire = spreads;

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

            int listedCount = _targets.Listed.Count;
            int share = (liveGuns + listedCount - 1) / Math.Max(1, listedCount);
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
            IHardPointTarget bestUnit = null;
            float bestDistanceSquared = float.PositiveInfinity;
            for (int pass = 0; pass < passes && bestUnit == null; pass++)
            for (int i = 0; i < _candidates.Count; i++)
            {
                TargetGroup group = _candidates.Groups[_candidates.GroupIndices[i]];
                // A group's candidates are contiguous, so leaving the chosen group ends the search.
                if (bestUnit != null && !ReferenceEquals(group, bestGroup)) break;
                if (!WeaponTargetSelectionJob.MatchesPreference(pass, true, preference.Prefers(group.TargetClass)))
                    continue;
                IHardPointTarget unit = targets.GetUnit(_candidates.Slots[i]);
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
            WeaponTargetSelectionJob.Result result, TargetGroup group, IHardPointTarget unit, int generation)
        {
            if (_isReleased || weapon.IsDestroyed || weapon.IsBusy || _modifiers.IsCloaked) return;

            // Ship positions in the selection batch may be a few batches old, so the pick is re-aimed live.
            if (_candidates.Version != targetVersion || result.CandidateIndex >= 0 &&
                (!CanAcquire(group) || !CanEngage(weapon, group.TargetClass) || !IsTargetValid(group, unit) || unit.Generation != generation ||
                 !HasFiringSolution(weapon, unit.Position)))
            {
                AttackSequenceDiagnostics.RecordTargetSelectionFallback(_candidates.Version != targetVersion
                    ? WeaponTargetSelectionJob.FALLBACK_TARGET_VERSION
                    : WeaponTargetSelectionJob.FALLBACK_INVALID_CANDIDATE);
                RecordFireStep(weapon, WeaponFireStep.StaleRetarget);
                CommitTargetSelectionSerial(weapon);
                return;
            }

            if (result.CandidateIndex < 0)
            {
                RecordFireStep(weapon, WeaponFireStep.NoTarget);
                DelayRetry(weapon);
                return;
            }

            Engage(weapon, group, unit);
        }

        // A turret turns to the target first; the salvo starts once the mount points at it.
        private void Engage(WeaponHardPoint weapon, TargetGroup group, IHardPointTarget unit)
        {
            float turnSeconds = weapon.TurnTowards(unit.Position);
            if (turnSeconds <= 0f)
            {
                AttackOrDelay(weapon, group, unit);
                return;
            }

            RecordFireStep(weapon, WeaponFireStep.TurnStarted, turnSeconds);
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
                {
                    RecordFireStep(weapon, WeaponFireStep.TurnDropped);
                    continue;
                }
                AttackOrDelay(weapon, salvo.Group, salvo.Unit);
            }
        }

        // A mount that could not start waits before selecting a target again, instead of re-running target selection
        // every frame.
        private void AttackOrDelay(WeaponHardPoint weapon, TargetGroup group, IHardPointTarget unit)
        {
            weapon.Attack(group, unit);
            int index = hardPoints.IndexOf(weapon);
            if (weapon.IsBusy)
            {
                RecordFireStep(weapon, WeaponFireStep.Started);
                _engagedGroups[index] = group;
                if (weapon.LeadsSalvo) QueueSalvoFollower(weapon.SalvoPartner, group, unit);
                return;
            }
            RecordFireStep(weapon, WeaponFireStep.Refused);
            _retryAt[index] =
                Time.time + UnityEngine.Random.Range(MIN_RETRY_INTERVAL, MAX_RETRY_INTERVAL);
        }

        // The second mount of a pair fires at the same hardpoint shortly after the first, through the turning-salvo
        // queue, which checks the target again.
        private void QueueSalvoFollower(WeaponHardPoint follower, TargetGroup group, IHardPointTarget unit)
        {
            if (follower.IsDestroyed) return;
            float delay = Mathf.Max(follower.TurnTowards(unit.Position), WeaponHardPoint.SALVO_FOLLOW_DELAY);
            follower.HoldFire(delay);
            _turningSalvos.Add(new PendingSalvo
            {
                HardPoint = follower,
                Group = group,
                Unit = unit,
                TargetGeneration = unit.Generation,
                FireTime = Time.time + delay
            });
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
            if (TryFireWeapon(weapon)) return;
            RecordFireStep(weapon, WeaponFireStep.NoTarget);
            DelayRetry(weapon);
        }

        // Dev-only fire log (BattleTelemetry compiles the body out of release players).
        private void RecordFireStep(WeaponHardPoint weapon, WeaponFireStep step, float seconds = 0f) =>
            BattleTelemetry.RecordFireStep(_faction, _telemetryName, weapon.WeaponType, step, seconds);

        private void DelayRetry(WeaponHardPoint weapon)
        {
            _retryAt[hardPoints.IndexOf(weapon)] =
                Time.time + UnityEngine.Random.Range(MIN_RETRY_INTERVAL, MAX_RETRY_INTERVAL);
        }

        private void Subscribe(TargetGroup group) => _targets.Subscribe(group, GroupDestroyedHandler);

        private void UnsubscribeIfUnused(TargetGroup group) => _targets.UnsubscribeIfUnused(group, GroupDestroyedHandler);

        // The version changes immediately so selections captured before the change fall back at commit.
        private void InvalidateCandidates()
        {
            _candidates.Bump();
            _candidates.MarkDirty();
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
            List<TargetGroup> listed = _targets.Listed;
            for (int i = listed.Count - 1; i >= 0; i--)
            {
                TargetGroup group = listed[i];
                if (!group.IsDestroyed) continue;
                listed.RemoveAt(i);
                UnsubscribeIfUnused(group);
                AttackSequenceDiagnostics.RecordTargetInvalidation();
            }

            _destroyedGroups++;
            if (_destroyedGroups * 2 >= _candidates.Groups.Count) InvalidateCandidates();
        }

        /// <summary>
        /// A new contact joins the candidates without rebuilding the others. It ranks right after the main target,
        /// where a rebuild would place the newest group.
        /// </summary>
        private void AddGroupCandidates(TargetGroup group)
        {
            _candidates.Bump();
            CancelWaits();
            if (_candidates.IsDirty) return;

            _candidates.InsertAfterMain(group, _attackCoordinator.TargetUnits);
        }

        /// <inheritdoc cref="WeaponCandidateTable.SortByDistance"/>
        private void SortListedGroupsByDistance() => _candidates.SortByDistance(_viewTransform);

        private void EnsureCandidates()
        {
            if (!_candidates.IsDirty) return;
            _candidates.ClearDirty();
            RebuildCandidates();
        }

        private void RebuildCandidates()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.WeaponRebuildCandidates.Auto())
            {
            long rebuildStart = Stopwatch.GetTimestamp();
#endif
            _candidates.Bump();
            _destroyedGroups = 0;
            _candidates.ClearLiveGroups();
            ReleaseCandidates();
            if (_targets.Main != null)
            {
                if (_targets.Main.IsDestroyed)
                {
                    TargetGroup destroyedMain = _targets.Main;
                    _targets.SetMainTarget(null, false);
                    UnsubscribeIfUnused(destroyedMain);
                    AttackSequenceDiagnostics.RecordTargetInvalidation();
                }
                else
                {
                    AddCandidates(_targets.Main);
                    _candidates.HasMainBlock = _candidates.Groups.Count > 0;
                }
            }

            List<TargetGroup> listed = _targets.Listed;
            for (int i = listed.Count - 1; i >= 0; i--)
            {
                TargetGroup group = listed[i];
                if (group.IsDestroyed)
                {
                    listed.RemoveAt(i);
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

        private void AddCandidates(TargetGroup group) => _candidates.Add(group, _attackCoordinator.TargetUnits);

        private void ReleaseCandidates() => _candidates.ReleaseAll(_attackCoordinator.TargetUnits);

        /// <inheritdoc cref="WeaponTargets.HasTarget"/>
        public bool HasTarget(IDamageableFacade healthFacade) => _targets.HasTarget(healthFacade);

        private static Vector3 GetTargetPosition(Dictionary<IHardPointTarget, Vector3> positions, IHardPointTarget unit)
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

        public void ApplyDamage(TargetGroup attackData, IHardPointTarget hardPointModel, WeaponProfile profile, float attackDelay,
            float damageDuration, IncomingMissile missile)
        {
            // Shots of a salvo whose hardpoint died after the salvo began still deal damage.
            if (_isReleased || attackData.IsDestroyed || !attackData.Contains(hardPointModel)) return;
            IEntity target = attackData.TargetEntity;
            float damage = profile.Damage * profile.GetDamageBias(attackData.TargetClass) *
                           _modifiers.GetDamageMultiplier(target) *
                           _damageMatrix.GetFactionDamageMultiplier(_damageFaction, profile.DamageType) *
                           BomberTorpedoDamage.GetMultiplier(_attackerClass, profile.Traits, attackData.TargetClass);
            if (SiegeDamage.HasSiegeBonus(_attackerClass) &&
                target.TryGetFacade(out IStructureKindFacade structure))
                damage *= SiegeDamage.GetMultiplier(_attackerClass, structure.Kind);
            int ticks = Mathf.Max(1, Mathf.CeilToInt(damageDuration / DAMAGE_TICK_INTERVAL));
            float expectedLoss = HealthLossEstimate.EstimateLoss(attackData, hardPointModel, damage, profile.DamageType,
                _damageMatrix, _attackerClass.IsStrikecraft()) / ticks;
            for (int i = 0; i < ticks; i++)
            {
                _attackCoordinator.ScheduleImpact(this, attackData, hardPointModel, damage / ticks, profile.DamageType,
                    attackDelay + damageDuration * i / ticks, missile, expectedLoss);
            }
        }

        public bool CommitImpact(TargetGroup attackData, IHardPointTarget hardPointModel, float damage,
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
            bool blasts = _blastProfile != null && _blastProfile.DamageType == damageType && !_followsHost;
            // Read before the hit: a kill can release the target.
            Vector3 blastCenter = blasts ? hardPointModel.Position : default;
            attackData.ApplyDamage(damage, damageType, targetId, _attackerClass.IsStrikecraft());
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BattleTelemetry.RecordImpact(_faction, _telemetryName, damageType, _modifiers.HullMultiplier > 1f,
                _playerRoster.Get(attackData.TargetEntity.Owner).Faction, GetTelemetryTarget(attackData),
                damage, shields - target.Shields, hull - target.Hull, target.IsDestroyed);
            if (attackData.TargetClass == ShipClass.Dreadnought)
                BattleTelemetry.RecordDreadnoughtHit(attackData.TargetEntity.Id, GetTelemetryTarget(attackData),
                    _telemetryName, damageType, damage, shields - target.Shields, hull - target.Hull, target.Shields,
                    target.Hull);
#endif
            if (blasts)
            {
                _weaponBlast.Detonate(attackData.TargetEntity, blastCenter,
                    _blastProfile.BlastDamage * _modifiers.DamageMultiplier, damageType, _blastProfile.BlastRadius);
            }

            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static string GetTelemetryTarget(TargetGroup attackData) =>
            attackData.TargetEntity.TryGetFacade(out IUnitTypeFacade type) ? type.UnitTypeId.ToString() : "Structure";
#endif

        private static bool IsTargetValid(TargetGroup attackData, IHardPointTarget hardPointModel) =>
            attackData.CanTarget(hardPointModel) && attackData.Contains(hardPointModel);

        private struct PendingSalvo
        {
            public WeaponHardPoint HardPoint;
            public TargetGroup Group;
            public IHardPointTarget Unit;
            public int TargetGeneration;
            public float FireTime;
        }
    }
}
