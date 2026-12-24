using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Platform.Assets
{
    /// <summary>
    /// Owns the battle's assets from the moment they start loading until the battle scope takes them. A setup screen
    /// may request them while it is open (<see cref="IBattlePrewarm"/>); the loading screen prepares them and reuses a
    /// matching request. Holds one asset set at a time: other assets release the previous set first, so the menu never
    /// holds more than the battle is about to load.
    /// </summary>
    public sealed class BattleAssetPreloader : IBattlePrewarm, IDisposable
    {
        // Choices change in bursts (a faction, then its team): a request loads once they rest this long.
        private const float REQUEST_SETTLE_SECONDS = 0.5f;

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// <summary>Loading tours only: false makes setup-screen requests do nothing.</summary>
        internal static bool IsMenuPrewarmEnabled { get; set; } = true;

        /// <summary>Loading tours only: false makes a restart release and load its assets again.</summary>
        internal static bool IsRestartReuseEnabled { get; set; } = true;
#else
        private static bool IsMenuPrewarmEnabled => true;
        private static bool IsRestartReuseEnabled => true;
#endif

        private readonly IAssetHandleLoader _loader;
        private readonly IBattlePreloadContribution _ui;
        private readonly PlanetCatalog _planets;
        private readonly float _settleSeconds;
        private readonly BattleFeatures _gameFeatures;
        private Preload _preload;
        // The battle is starting: the preload belongs to the scene load, setup screens can no longer change it.
        private bool _isClaimed;
        private BattlePreloadKey _claimedKey;

        public BattleAssetPreloader(IAssetHandleLoader loader, IBattlePreloadContribution ui, PlanetCatalog planets,
            float settleSeconds = REQUEST_SETTLE_SECONDS, BattleFeatures gameFeatures = BattleFeatures.All)
        {
            _gameFeatures = gameFeatures;
            _loader = loader;
            _ui = ui;
            _planets = planets;
            _settleSeconds = settleSeconds;
        }

        public void Request(BattleDefinition battle)
        {
            if (_isClaimed || !IsMenuPrewarmEnabled) return;
            // GameFlow limits the battle the same way when it starts, so both have the same key.
            battle = battle.LimitedTo(_gameFeatures);
            var key = new BattlePreloadKey(battle, false);
            if (_preload != null && _preload.Key.Equals(key)) return;
            Release();
            var preload = new Preload(key, new CachedAssetService(_loader));
            _preload = preload;
            preload.Loading = LoadRequestedAsync(preload, battle);
        }

        public void Cancel()
        {
            if (!_isClaimed) Release();
        }

        /// <summary>
        /// The battle starts loading: a request for the same assets now belongs to the scene load and outlives the
        /// menu; any other request is released.
        /// </summary>
        /// <summary>
        /// The battle starts loading: a request for the same assets now belongs to the scene load and outlives the
        /// menu; any other request is released.
        /// </summary>
        public void Claim(BattleDefinition battle, bool restoresSave)
        {
            _claimedKey = new BattlePreloadKey(battle, restoresSave);
            if (_preload != null && !_preload.Key.Equals(_claimedKey)) Release();
            _isClaimed = true;
            if (_preload != null) _preload.IsUrgent = true;
        }

        /// <summary>
        /// A battle closes while a battle with the same assets starts (Restart): its assets stay loaded for the new
        /// battle instead of being released and loaded again. False = the caller releases them.
        /// </summary>
        public bool TryKeep(BattleDefinition closing, CachedAssetService assets)
        {
            if (!_isClaimed || _preload != null || !IsRestartReuseEnabled) return false;
            // A battle that restored a save holds every prefab a new battle needs, so it is kept as a plain start.
            if (!_claimedKey.Equals(new BattlePreloadKey(closing, false))) return false;
            _preload = new Preload(_claimedKey, assets) { Loading = Task.CompletedTask, IsReady = true };
            return true;
        }

        public async Awaitable PrepareAsync(BattleDefinition battle, bool restoresSave, CancellationToken cancellationToken)
        {
            var key = new BattlePreloadKey(battle, restoresSave);
            Preload preload = _preload;
            if (preload != null && preload.Key.Equals(key))
            {
                preload.IsUrgent = true;
                while (!preload.Loading.IsCompleted) await Awaitable.NextFrameAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (preload == null || !preload.IsReady || !ReferenceEquals(_preload, preload))
            {
                // No matching request, or it failed: load here, where a failure reaches the caller.
                Release();
                preload = new Preload(key, new CachedAssetService(_loader));
                _preload = preload;
                preload.Loading = Task.CompletedTask;
            }

            // Not ready again until the map's planet is in: a setup screen's request never loads a planet.
            bool hasAssets = preload.IsReady;
            preload.IsReady = false;
            try
            {
                if (!hasAssets)
                    await BattleAssetPreload.LoadAsync(preload.Assets, battle, restoresSave, _ui, cancellationToken);
                await BattleAssetPreload.LoadPlanetAsync(preload.Assets, _planets, battle, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                preload.IsReady = true;
            }
            catch
            {
                if (ReferenceEquals(_preload, preload)) Release();
                throw;
            }
        }

        public CachedAssetService TakeAssets()
        {
            if (_preload == null || !_preload.IsReady)
                throw new InvalidOperationException("Battle assets must finish preloading before the battle scope builds.");
            CachedAssetService assets = _preload.Assets;
            _preload = null;
            _isClaimed = false;
            return assets;
        }

        public void Dispose()
        {
            _isClaimed = false;
            Release();
        }

        private async Task LoadRequestedAsync(Preload preload, BattleDefinition battle)
        {
            CancellationToken cancellationToken = preload.Cancellation.Token;
            try
            {
                float waited = 0f;
                while (waited < _settleSeconds && !preload.IsUrgent)
                {
                    await Awaitable.NextFrameAsync(cancellationToken);
                    waited += Time.unscaledDeltaTime;
                }

                await BattleAssetPreload.LoadAsync(preload.Assets, battle, false, _ui, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                preload.IsReady = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Replaced or cancelled by Release, which already freed the handles.
            }
            catch (InvalidOperationException exception)
            {
                // An asset failed to load and nobody awaits a setup-screen request: report it and drop the set. The
                // loading screen loads the assets again and fails there with the same cause.
                Debug.LogException(exception);
                if (ReferenceEquals(_preload, preload)) Release();
            }
        }

        private void Release()
        {
            if (_preload == null) return;
            Preload preload = _preload;
            _preload = null;
            // The token source is left to the garbage collector: a running request still awaits on its token.
            preload.Cancellation.Cancel();
            preload.Assets.Dispose();
        }

        private sealed class Preload
        {
            public Preload(BattlePreloadKey key, CachedAssetService assets)
            {
                Key = key;
                Assets = assets;
            }

            public BattlePreloadKey Key { get; }
            public CachedAssetService Assets { get; }
            public CancellationTokenSource Cancellation { get; } = new CancellationTokenSource();
            public Task Loading { get; set; }
            public bool IsReady { get; set; }
            // The battle is starting: skip the rest of the settle wait.
            public bool IsUrgent { get; set; }
        }
    }
}
