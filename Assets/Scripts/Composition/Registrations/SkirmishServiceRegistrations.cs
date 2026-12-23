using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Services.Cheats;
using EmpireAtWar.Ui.Hud.UnitOverlays;
using EmpireAtWar.Utils;
using UnityEngine;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public static class SkirmishServiceRegistrations
    {
        public static void Register(IContainerBuilder builder, IAssetService assets, Transform owner,
            ImpactVfx impactEffectPrefab, UnitExplosionVfx unitExplosionPrefab,
            UnitExplosionVfx orbitalHitExplosionPrefab, ShockwaveVfx unitShockwavePrefab,
            Material rangeDebugLineMaterial, ShipSfxData shipSfxData, InterfaceSfxData interfaceSfxData,
            ShipAmbienceData shipAmbienceData, ShipSfxSources shipSfxSourcesPrefab,
            CameraService cameraService, Material battleMarkerIconMaterial, Material battleMarkerFrameMaterial)
        {
            builder.RegisterInstance(shipSfxData);
            builder.RegisterInstance(interfaceSfxData);
            builder.RegisterInstance(shipAmbienceData);
            ShipSfxSources sources = Object.Instantiate(shipSfxSourcesPrefab, owner);
            builder.RegisterComponent(sources);
            builder.Register<ShipSfxService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<InterfaceSfxService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AbilityTargetingSfx>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ShipAmbienceService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            ImpactVfx impactView = Object.Instantiate(impactEffectPrefab, owner);
            builder.RegisterComponent(impactView).AsImplementedInterfaces().AsSelf();
            builder.Register<ImpactEffects>(Lifetime.Singleton);
            builder.Register<BoltFlightBatch>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShotPoolPrewarmer>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FighterPoseBatch>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronOrderScheduler>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronTargetIndex>(Lifetime.Singleton);
            builder.Register<CombatAttackCoordinator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<WeaponBlast>(Lifetime.Singleton);
            builder.Register<IncomingMissileRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<RangeDebugModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<DebugRangeCircleFactory>(Lifetime.Singleton).WithParameter(rangeDebugLineMaterial);
            AssetRegistrations.RegisterShared<CameraData>(builder, assets);
            AssetRegistrations.RegisterShared<CinematicCameraData>(builder, assets);
            AssetRegistrations.RegisterShared<SharedSelectionData>(builder, assets);
            builder.Register<MarqueeSelectionModel>(Lifetime.Singleton);
            // Singleton, not Scoped: entity child scopes would each build their own copy of a battle-wide view.
            builder.RegisterComponentOnNewGameObject<MarqueeSelectionView>(Lifetime.Singleton, nameof(MarqueeSelectionView))
                .UnderTransform(owner).AsImplementedInterfaces().AsSelf();
            builder.Register<MarqueeDragInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterComponentOnNewGameObject<HealthOverlayView>(Lifetime.Singleton, nameof(HealthOverlayView))
                .UnderTransform(owner).AsImplementedInterfaces().AsSelf();
            builder.Register<HealthOverlayPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterComponent(cameraService).AsImplementedInterfaces().AsSelf();
            // Same registration position as before: tick order (BattleScopeTickOrderSnapshotTests) is unchanged.
            // Ship and squadron markers register from their entity scopes; one shared layer keeps them selectable.
            builder.RegisterComponentOnNewGameObject<BattleMarkerLayer>(Lifetime.Singleton, nameof(BattleMarkerLayer))
                .UnderTransform(owner)
                .WithParameter("iconMaterial", battleMarkerIconMaterial)
                .WithParameter("frameMaterial", battleMarkerFrameMaterial)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<UiHitTest>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<InputLockService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PointerInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PointerOverUiService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PointerGestures>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CameraInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SelectionInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitOrderInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<MapObstacleContactProvider>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HazardService>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<HazardEffectsPresenter>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<ShipNavigationService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipFacingSolveScheduler>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipNavigationMapPreparer>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<RadarScanService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitWreckService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitExplosionService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter("destructionPrefab", unitExplosionPrefab)
                .WithParameter("orbitalHitPrefab", orbitalHitExplosionPrefab)
                .WithParameter("shockwavePrefab", unitShockwavePrefab)
                .WithParameter("camera", cameraService.SceneCamera);
            builder.Register<SelectionQuery>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SelectionService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SelectionSfx>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ZoomShadowDistance>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<CameraAntiAliasing>(Lifetime.Singleton).AsImplementedInterfaces();
        }
    }
}
