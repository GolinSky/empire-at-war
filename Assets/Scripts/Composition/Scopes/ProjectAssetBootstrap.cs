using System;
using System.Threading;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Platform.Scenes;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Popups;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud;
using EmpireAtWar.Ui.Menu.Main;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// Loads what the project container needs before it builds: Addressables, the main-menu assets and, when the
    /// game starts in the battle scene, the battle preload. Owns the loader, the project assets and the battle
    /// preloader until <see cref="Dispose"/>.
    /// </summary>
    public sealed class ProjectAssetBootstrap : IDisposable
    {
        private readonly BattleSession _session;
        private readonly PlanetCatalog _planets;

        public ProjectAssetBootstrap(BattleSession session, PlanetCatalog planets)
        {
            _session = session;
            _planets = planets;
            Loader = new AddressableHandleLoader();
            Assets = new CachedAssetService(Loader);
            BattlePreloader = new BattleAssetPreloader(Loader, new UiBattlePreload(), planets,
                gameFeatures: session.GameFeatures);
        }

        public AddressableHandleLoader Loader { get; }
        public CachedAssetService Assets { get; }
        public BattleAssetPreloader BattlePreloader { get; }

        // A failed startup releases everything it loaded and rethrows; cancellation leaves cleanup to Dispose.
        public async Awaitable RunAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Loader.InitializeAsync(cancellationToken);
                LoadingCheckpoints.Mark(LoadingCheckpoint.AddressablesInitialized);
                BeginProjectPreloads();
                await Assets.CompletePreloadsAsync(cancellationToken);
                RegisterFactionKeys();
                RegisterUnitKeys();
                PlanetKeys.Register(_planets);
                SceneType scene = Assets.Load<SceneData>(nameof(SceneData)).GetCurrentScene();
                if (scene == SceneType.Battle)
                    await BattlePreloader.PrepareAsync(_session.Battle, _session.PendingBattleSave != null, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            var failures = new CleanupFailures();
            failures.Attempt(Assets.Dispose);
            failures.Attempt(BattlePreloader.Dispose);
            failures.Attempt(Loader.Dispose);
            failures.ThrowIfAny();
        }

        private void BeginProjectPreloads()
        {
            Assets.BeginPreload<SceneData>(nameof(SceneData));
            Assets.BeginPreload<MusicAudioData>(nameof(MusicAudioData));
            Assets.BeginPreloadComponent<AudioSource>(MusicService.SOURCE_KEY);
            Assets.BeginPreload<FactionCatalog>(nameof(FactionCatalog));
            Assets.BeginPreload<UnitCatalog>(nameof(UnitCatalog));
            Assets.BeginPreload<TooltipSettings>(nameof(TooltipSettings));
            Assets.BeginPreload<TooltipIconData>(nameof(TooltipIconData));
            Assets.BeginPreloadComponent<UiService>(nameof(UiService));
            Assets.BeginPreloadComponent<MainMenuUi>(nameof(MainMenuUi));
            Assets.BeginPreloadComponent<FadeUi>(nameof(FadeUi));
            Assets.BeginPreloadComponent<TooltipUi>(nameof(TooltipUi));
            // A Steam invite can open over any setup screen while battle assets load in the background; a first
            // synchronous load there would wait for all of them.
            Assets.BeginPreloadComponent<AcceptPopupUi>(nameof(AcceptPopupUi));
            Assets.BeginPreloadComponent<PopupBlockerUi>(nameof(PopupBlockerUi));
        }

        private void RegisterFactionKeys()
        {
            foreach (FactionDefinition faction in Assets.Load<FactionCatalog>(nameof(FactionCatalog)).Factions)
            {
                FactionLogKeys.Register(faction.Id, faction.Key);
                ResearchKeys.Register(faction);
            }
        }

        private void RegisterUnitKeys()
        {
            UnitCatalog units = Assets.Load<UnitCatalog>(nameof(UnitCatalog));
            foreach (UnitDefinition ship in units.Ships)
            {
                UnitKeys.Register(ship.TypeId, ship.Key);
            }

            foreach (UnitDefinition squadron in units.Squadrons)
            {
                UnitKeys.Register(squadron.TypeId, squadron.Key);
            }
        }
    }
}
