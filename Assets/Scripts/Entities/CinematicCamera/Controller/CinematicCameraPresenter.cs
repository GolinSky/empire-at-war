using EmpireAtWar.Battle.Health;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Entities.CinematicCamera.Model;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Utils;
using UnityEngine;
using EmpireAtWar.Lifecycle;
using Random = System.Random;

namespace EmpireAtWar.Entities.CinematicCamera.Controller
{
    public class CinematicCameraPresenter : IUiCancelHandler, ICinematicCameraController, ICinematicReturnPose, IInitializable,
        ILateTickable, ILateDisposable, IObserver<BattleState>
    {
        private const long NO_TARGET = -1;

        private readonly ICameraService _cameraService;
        private readonly IInputLock _inputLock;
        private readonly IPointerInput _pointerInput;
        private readonly IHudVisibility _hud;
        private readonly IUiCancelRouter _cancelRouter;
        private readonly IEntityLocator _entityLocator;
        private readonly INotifier<BattleState> _battleState;
        private readonly ILayerService _layerService;
        private readonly UnitActionTargetingModel _unitTargeting;
        private readonly SuperWeaponTargetingModel _superWeaponTargeting;
        private readonly IShipAbilityTargeting _abilityTargeting;
        private System.IDisposable _inputLockHandle;

        private readonly CinematicCameraModel _model;
        private readonly CinematicCameraData _settings;
        private readonly IMapModelObserver _mapModel;
        private readonly CameraData _cameraData;
        private readonly CinematicActivityTracker _activityTracker = new();
        private readonly CinematicInterestScorer _scorer;
        private readonly CinematicShotSequencer _sequencer;
        private readonly List<CinematicCandidate> _candidates = new();

        private Vector3 _savedPosition;
        private Quaternion _savedRotation;
        private CinematicShot _shot;
        private Vector3 _anchorPosition;
        private Quaternion _anchorRotation;
        private Vector3 _focusOffset;

        private float _shotDuration;
        private float _shotElapsed;
        private float _sampleTimer;
        private float _framingDistance;

        private long _targetId = NO_TARGET;

        private int _enterFrame;

        private bool _isTargetLost;
        private bool _isCutPending;
        private bool _isExitRequested;
        private bool _isBattleEnded;
        private bool _isFocused;

        public CinematicCameraPresenter(
            ICameraService cameraService,
            IInputLock inputLock,
            IPointerInput pointerInput,
            IHudVisibility hud,
            IUiCancelRouter cancelRouter,
            IEntityLocator entityLocator,
            INotifier<BattleState> battleState,
            IPlayerRoster playerRoster,
            CinematicCameraModel model,
            CinematicCameraData cinematicCameraData,
            IMapModelObserver mapModel,
            CameraData cameraData,
            ILayerService layerService,
            UnitActionTargetingModel unitTargeting,
            SuperWeaponTargetingModel superWeaponTargeting,
            IShipAbilityTargeting abilityTargeting)
        {
            _model = model;
            _settings = cinematicCameraData;
            _mapModel = mapModel;
            _cameraData = cameraData;
            _cameraService = cameraService;
            _inputLock = inputLock;
            _pointerInput = pointerInput;
            _hud = hud;
            _cancelRouter = cancelRouter;
            _entityLocator = entityLocator;
            _battleState = battleState;
            _layerService = layerService;
            _unitTargeting = unitTargeting;
            _superWeaponTargeting = superWeaponTargeting;
            _abilityTargeting = abilityTargeting;

            Random random = new Random();
            _scorer = new CinematicInterestScorer(settings: _settings, random: random, relations: playerRoster);
            _sequencer = new CinematicShotSequencer(random, _settings.MinShotDuration, _settings.MaxShotDuration);
        }

        public void Initialize()
        {
            _battleState.AddObserver(this);
            _cameraService.SetCullingMask(_layerService.CoreGameCameraMask);
        }

        public void LateDispose()
        {
            _battleState.RemoveObserver(this);
            if (_model.IsActive)
            {
                Unsubscribe();
            }
        }

        public void Enter()
        {
            if (_model.IsActive || _isBattleEnded)
            {
                return;
            }

            _savedPosition = _cameraService.CameraPosition;
            _savedRotation = _cameraService.CameraTransform.rotation;
            _inputLockHandle = _inputLock.Acquire();
            _unitTargeting.Cancel();
            _superWeaponTargeting.Cancel();
            _abilityTargeting.CancelTargeting();
            _hud.SetHudVisible(false);
            _cameraService.SetCullingMask(_layerService.CinemaCameraMask);
            Focus();
            _pointerInput.PrimaryReleased += OnPointerReleased;
            _model.SetActive(true);
            _enterFrame = Time.frameCount;

            _activityTracker.Clear();
            SampleActivity();
            _targetId = NO_TARGET;
            StartShot(_sequencer.First());
        }

        public bool TryGetReturnPose(out Vector3 position, out Quaternion rotation)
        {
            position = _savedPosition;
            rotation = _savedRotation;
            return _model.IsActive;
        }

        public void UpdateState(BattleState state)
        {
            _isBattleEnded = state == BattleState.Ended;
        }

        public void LateTick()
        {
            if (!_model.IsActive)
            {
                return;
            }

            if (_isExitRequested || _isBattleEnded)
            {
                Exit();
                return;
            }

            float deltaTime = Time.unscaledDeltaTime;
            _sampleTimer -= deltaTime;
            if (_sampleTimer <= 0f)
            {
                SampleActivity();
            }

            _shotElapsed += deltaTime;
            UpdateAnchor();
            if (_shotElapsed >= _shotDuration)
            {
                StartShot(_sequencer.Next(_shot.Type));
            }

            if (_targetId == NO_TARGET)
            {
                return;
            }

            Pose desired = CinematicShotSolver.Solve(
                _shot,
                _anchorPosition,
                _anchorRotation,
                _focusOffset,
                _framingDistance,
                _settings.WideShotDistanceMultiplier,
                _cameraService.FieldOfView,
                Mathf.Clamp01(_shotElapsed / _shotDuration));

            Vector3 lookPoint = _shot.Type == CinematicShotType.Wide
                ? _anchorPosition + _focusOffset
                : _anchorPosition;
            Vector3 min = new Vector3(_mapModel.SizeRange.Min.x, _cameraData.ZoomRange.Min, _mapModel.SizeRange.Min.y);
            Vector3 max = new Vector3(_mapModel.SizeRange.Max.x, _cameraData.ZoomRange.Max, _mapModel.SizeRange.Max.y);
            desired = CinematicShotSolver.ConstrainPose(desired, lookPoint, min, max, _cameraData.ZoomRange.Max);

            if (_isCutPending)
            {
                _isCutPending = false;
                _cameraService.SetPose(desired.position, desired.rotation);
                return;
            }

            float blend = 1f - Mathf.Exp(-_settings.FollowSharpness * deltaTime);
            Pose blended = CinematicShotSolver.InterpolatePose(
                _cameraService.CameraPosition, desired, lookPoint, blend);
            blended = CinematicShotSolver.ConstrainPose(blended, lookPoint, min, max, _cameraData.ZoomRange.Max);
            _cameraService.SetPose(blended.position, blended.rotation);
        }

        private void StartShot(CinematicShot shot)
        {
            _shot = shot;
            _shotDuration = shot.Duration;
            _shotElapsed = 0f;
            CollectCandidates();

            if (!_scorer.TrySelect(_candidates, _targetId, out CinematicSelection selection))
            {
                _targetId = NO_TARGET;
                return;
            }

            // Cut when switching subjects; glide when re-framing the same subject.
            _isCutPending = selection.Target.Id != _targetId;
            _targetId = selection.Target.Id;
            _isTargetLost = false;
            _framingDistance = _settings.GetClassProfile(selection.Target.ShipClass).FramingDistance;
            _focusOffset = selection.FocusOffset.ToUnity();
            UpdateAnchor();
        }

        private void UpdateAnchor()
        {
            if (_targetId == NO_TARGET || _isTargetLost)
            {
                return;
            }

            if (!_entityLocator.TryGetEntity(_targetId, out IEntity entity) || entity.Status.IsDestroyed)
            {
                // Linger briefly on the wreck before moving on.
                _isTargetLost = true;
                _shotDuration = Mathf.Min(_shotDuration, _shotElapsed + _settings.DestroyedTargetLinger);
                return;
            }

            Transform target = entity.GetFacade<IEntityTransformFacade>().Transform;
            _anchorPosition = target.position;
            _anchorRotation = target.rotation;
            if (entity.TryGetFacade<IMoveFacade>(out IMoveFacade movement))
            {
                _framingDistance = CinematicShotSolver.CalculateFramingDistance(
                    _settings.GetClassProfile(entity.Status.ShipClass).FramingDistance,
                    movement.NavigationRadius, _cameraService.FieldOfView);
            }
        }

        private void CollectCandidates()
        {
            _candidates.Clear();
            float time = Time.unscaledTime;
            foreach (IEntity entity in _entityLocator.Entities)
            {
                if (entity.Status.IsDestroyed)
                {
                    continue;
                }

                Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                if (entity.IsHiddenByFog())
                {
                    continue;
                }

                _candidates.Add(new CinematicCandidate(
                    id: entity.Id,
                    position: position.ToNumerics(),
                    shipClass: entity.Status.ShipClass,
                    owner: entity.Owner,
                    secondsSinceDamaged: _activityTracker.GetSecondsSinceDamaged(entity.Id, time)));
            }
        }

        private void SampleActivity()
        {
            _sampleTimer = _settings.ActivitySampleInterval;
            float time = Time.unscaledTime;
            foreach (IEntity entity in _entityLocator.Entities)
            {
                if (!entity.Status.IsDestroyed)
                {
                    _activityTracker.Sample(
                        entity.Id,
                        entity.Health().Hull + entity.Health().Shields,
                        time);
                }
            }
        }

        private void OnPointerReleased(Vector2 _)
        {
            // The release of the click that opened the mode must not close it.
            if (Time.frameCount != _enterFrame)
            {
                RequestExit();
            }
        }

        public bool TryCancel()
        {
            if (!_isFocused) return false;
            RequestExit();
            return true;
        }

        private void Focus()
        {
            _isFocused = true;
            _cancelRouter.Focus(this);
        }

        private void Unfocus()
        {
            if (!_isFocused) return;
            _isFocused = false;
            _cancelRouter.Unfocus(this);
        }

        private void RequestExit()
        {
            _isExitRequested = true;
        }

        private void Exit()
        {
            Unsubscribe();
            _isExitRequested = false;
            _targetId = NO_TARGET;
            _cameraService.SetPose(_savedPosition, _savedRotation);
            _hud.SetHudVisible(true);
            _cameraService.SetCullingMask(_layerService.CoreGameCameraMask);
            _inputLockHandle.Dispose();
            _model.SetActive(false);
        }

        private void Unsubscribe()
        {
            Unfocus();
            _pointerInput.PrimaryReleased -= OnPointerReleased;
        }
    }
}
