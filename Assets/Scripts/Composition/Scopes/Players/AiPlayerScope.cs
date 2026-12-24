using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using UnityEngine;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public sealed class AiPlayerScope : AssetLifetimeScope
    {
        private PlayerSlot _owner;
        private BattlePlayer _player;

        /// <param name="player">The line-up's AI player, or an AI version of a human slot taken over online.</param>
        public void ConfigurePlayer(BattlePlayer player)
        {
            _player = player;
            _owner = player.Slot;
        }

        protected override void Configure(IContainerBuilder builder)
        {
            base.Configure(builder);
            builder.RegisterInstance(_owner);
            BattleScope battleScope = (BattleScope)Parent;
            BattlePlayer player = _player;
            ProductionAccessRegistrations.Register(builder, battleScope.Battle, player);
            battleScope.Modules.ConfigurePlayer(builder, player, transform, runsAi: true);
            builder.RegisterInstance(new UnitRequestFactory(player.Has(BattleFeatures.SuperWeapons)))
                .AsImplementedInterfaces().AsSelf();
            UnitFactoryRegistrations.Register(builder);
            builder.Register<SquadronPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamBaseSquadronLauncher>(Lifetime.Singleton).As<ISquadronLauncher>();
            builder.Register<EnemyStrategicDecisionModel>(Lifetime.Singleton);
            builder.Register<AiTeamMembership>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AllyAiMarkerSource>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AllyAiMarkerEmitter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EnemyStrategicContextBuilder>(Lifetime.Singleton);
            builder.Register<EnemyStationPressureTracker>(Lifetime.Singleton);
            builder.Register<EnemyRecoveryAnchor>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EnemyPatrolService>(Lifetime.Singleton);
            builder.Register<EnemyPatrolSafety>(Lifetime.Singleton);
            builder.Register<EnemyPatrolShipController>(Lifetime.Singleton);
            builder.Register<EnemyStealthScout>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EnemyTaskForceExecutor>(Lifetime.Singleton);
            builder.Register<EnemyStructurePlacementService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(Assets.LoadComponent<BoxCollider>(
                    SpaceStationAssets.GetViewKey(battleScope.Factions.Get(
                        battleScope.Battle.GetProductionHost(player).Slot.Faction))));
            // The tutorial director gives the tutorial enemy its only orders; no strategic AI moves its units.
            if (player.HasDirectCombatAi || battleScope.Battle.Mode == GameMode.Tutorial)
                builder.Register<DirectCombatAiState>(Lifetime.Singleton).AsImplementedInterfaces();
            else
                builder.Register<EnemyUnitCommander>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EnemyShipAbilityController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter<SimulationModel>(resolver => battleScope.Battle.Mode == GameMode.BattleSimulation
                    ? resolver.Resolve<SimulationModel>() : null);
            builder.Register<SuperWeaponModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (player.Has(BattleFeatures.SuperWeapons) && player.Has(BattleFeatures.Economy))
                builder.Register<AiSuperWeaponSaveSource>(Lifetime.Singleton).AsImplementedInterfaces();
            else
                builder.Register<SuperWeaponSaveSource>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<EnemyUnitLimitModel>(Lifetime.Singleton);
            builder.Register<EnemySquadronCommander>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EnemyForwardSpawnAnchors>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<FactionRoster>(Lifetime.Singleton)
                .WithParameter(battleScope.Factions.Get(_owner.Faction))
                .WithParameter(player.Features);
            builder.Register<EnemyFactionModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AiStationLevelReplicatedState>(Lifetime.Singleton).AsImplementedInterfaces();
            // With an economy, EnemyService spawns the station; without one only the station spawner remains.
            if (player.OwnsStation && !player.Has(BattleFeatures.Economy))
                builder.Register<StationSpawner>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }
    }
}
