using EmpireAtWar.Core;
using System.Collections.Generic;
using System.Threading;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Ui.Base;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>The ordered battle startup steps; awaited by <see cref="BattleOrchestrator"/> while loading.</summary>
    public sealed class BattleStartupSequence : IBattleStartupSequence
    {
        private const float FADE_OUT_DURATION = 0.5f;
        // Squadrons built per frame behind the loading cover, in milliseconds of work.
        private const double SQUADRON_PREWARM_BUDGET_MILLISECONDS = 8.0;

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// <summary>Loading tours only: replaces the budget; 0 = one squadron per frame.</summary>
        internal static double? SquadronPrewarmBudgetOverride { get; set; }

        private static double SquadronPrewarmBudgetMilliseconds =>
            SquadronPrewarmBudgetOverride ?? SQUADRON_PREWARM_BUDGET_MILLISECONDS;
#else
        private static double SquadronPrewarmBudgetMilliseconds => SQUADRON_PREWARM_BUDGET_MILLISECONDS;
#endif

        private readonly IBattleMapLoader _mapLoader;
        private readonly IMapModelObserver _mapModel;
        private readonly IPlayerRegistry _playerRegistry;
        private readonly IPlayerRoster _playerRoster;
        private readonly ILocalPlayer _localPlayer;
        private readonly ICameraService _cameraService;
        private readonly IReadOnlyList<IBattleRevealStep> _revealSteps;
        private readonly IFadeService _fadeService;
        private readonly BattleDefinition _battle;
        private readonly IBattleRestoreStep _restore;
        private readonly ShotPoolPrewarmer _shots;
        private readonly IAssetService _assets;
        private readonly IMatchSession _session;
        private readonly IBattleStartGate _startGate;
        private readonly ILoadingFramePacing _pacing;

        public BattleStartupSequence(
            IBattleMapLoader mapLoader,
            IMapModelObserver mapModel,
            IPlayerRegistry playerRegistry,
            IPlayerRoster playerRoster,
            ILocalPlayer localPlayer,
            ICameraService cameraService,
            IReadOnlyList<IBattleRevealStep> revealSteps,
            IFadeService fadeService, BattleDefinition battle, IBattleRestoreStep restore,
            ShotPoolPrewarmer shots, IAssetService assets, IMatchSession session, IBattleStartGate startGate,
            ILoadingFramePacing pacing)
        {
            _pacing = pacing;
            _mapLoader = mapLoader;
            _mapModel = mapModel;
            _playerRegistry = playerRegistry;
            _playerRoster = playerRoster;
            _localPlayer = localPlayer;
            _cameraService = cameraService;
            _revealSteps = revealSteps;
            _fadeService = fadeService;
            _battle = battle;
            _restore = restore;
            _shots = shots;
            _assets = assets;
            _session = session;
            _startGate = startGate;
        }

        public async Awaitable RunAsync(CancellationToken cancellationToken)
        {
            // Covered before the first rendered frame, so map building and spawning stay hidden.
            _fadeService.Cover();
            // Player contexts register their station spawners in their own kernels' Start this frame.
            await Awaitable.NextFrameAsync(cancellationToken);
            await _mapLoader.LoadAsync(cancellationToken);
            LoadingCheckpoints.Mark(LoadingCheckpoint.MapLoaded);
            await _shots.PrewarmRosterAsync(_assets, _battle, cancellationToken);
            LoadingCheckpoints.Mark(LoadingCheckpoint.ShotsPrewarmed);
            // Online clients get the host's stations as replicated spawns.
            if (!_restore.TryRestore())
            {
                foreach (PlayerSlot player in _playerRoster.Players)
                {
                    if (_session.IsAuthority && _battle.GetPlayer(player.Id).OwnsStation)
                        _playerRegistry.GetStationSpawner(player.Id).Spawn();
                }
                _cameraService.MoveTo(_localPlayer.Id.IsNone ? MapCenter() : _mapModel.GetStationPosition(_localPlayer.Id));
            }
            LoadingCheckpoints.Mark(LoadingCheckpoint.StationsSpawned);
            // Prewarmed squadrons take entity ids, which only the authority allocates; a client builds the
            // host's squadrons on demand under the host's ids. Run after restore/station spawn so
            // UniqueIdGenerator is already past all restored ids before stowed squadrons allocate new ones.
            if (_session.IsAuthority)
            {
                // One budget for all players: a pool that finishes early leaves the rest of the frame to the next.
                var budget = new FrameBudget(SquadronPrewarmBudgetMilliseconds);
                foreach (PlayerSlot player in _playerRoster.Players)
                    await _playerRegistry.GetSquadronPrewarmer(player.Id).PrewarmAsync(budget, cancellationToken);
            }
            LoadingCheckpoints.Mark(LoadingCheckpoint.SquadronsPrewarmed);
            // Spawned stations register their fog vision in their contexts' Start.
            await Awaitable.NextFrameAsync(cancellationToken);
            await Awaitable.NextFrameAsync(cancellationToken);
            await _shots.CompletePrewarmAsync(cancellationToken);
            foreach (IBattleRevealStep step in _revealSteps)
                step.RevealImmediately();
            // This PC has loaded: waiting for the others and the reveal run at the player's own frame pacing.
            _pacing.EndLoading();
            // Online: every PC has loaded before the cover lifts; clients have the host's baseline by then.
            await _startGate.WaitAsync(cancellationToken);
            LoadingCheckpoints.Mark(LoadingCheckpoint.StartGatePassed);
            // Render the revealed battle once while the loading cover is still visible.
            await Awaitable.NextFrameAsync(cancellationToken);
            LoadingCheckpoints.MarkRevealStarted();
            await _fadeService.FadeOutAsync(FADE_OUT_DURATION, cancellationToken);
        }

        // A spectator (SpectatorLocalPlayer) owns no station and starts over the middle of the map.
        private Vector3 MapCenter()
        {
            Vector2 center = (_mapModel.SizeRange.Min + _mapModel.SizeRange.Max) * 0.5f;
            return new Vector3(center.x, 0f, center.y);
        }
    }
}
