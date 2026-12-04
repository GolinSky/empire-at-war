using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Networking;
using global::VContainer;
using global::VContainer.Unity;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// Battle services that differ by network role. Offline and host simulate; the host also replicates and
    /// receives client commands. A client sends commands, renders replicated entities and never deals damage.
    /// </summary>
    public static class NetworkBattleRegistrations
    {
        public static void Register(IContainerBuilder builder, OnlineMatchService online, Transform root)
        {
            OnlineRole role = online.IsInBattle ? online.Role : OnlineRole.None;
            builder.Register<ReplicatedStateRegistry>(Lifetime.Singleton);
            builder.RegisterInstance(new NetworkStatusModel(role != OnlineRole.None));
            builder.RegisterInstance<IPingSource>(new NetworkPingSource(role));
            builder.Register<MirrorMatchConnection>(Lifetime.Singleton).As<IMatchConnection>();
            if (role == OnlineRole.Client)
            {
                builder.Register<ReplicatedFocusFireCounts>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                RegisterClient(builder);
                RegisterDiagnostics(builder, root);
                return;
            }

            builder.Register<AuthorityCommandSink>(Lifetime.Singleton).As<IPlayerCommandSink>().AsSelf();
            builder.Register<MarkerResolutionWatcher>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<TargetGroupFactory>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronLaunchSlots>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<LocalFocusFireCounts>(Lifetime.Singleton).As<IFocusFireCounts>();
            if (role == OnlineRole.None)
            {
                builder.Register<ImmediateBattleStartGate>(Lifetime.Singleton).As<IBattleStartGate>();
                return;
            }

            builder.Register<NetworkTickService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostCommandReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HostTacticalMarkerSender>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HostTacticalMarkerReplySender>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HostBattleStartGate>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HostMatchStateSender>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostReplicatedStateSender>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostCombatEventSender>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostWeaponTargetSender>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostVisionRevealSender>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostShipRouteSender>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostUnitOrderSender>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostFocusFireSender>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HostBattleRecordSender>(Lifetime.Singleton);
            builder.Register<OnlineHostGameCommand>(Lifetime.Singleton).As<IGameFlow>();
            builder.Register<AbandonedPlayerTakeover>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<OnlineBattleLifetime>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HostNetworkStats>(Lifetime.Singleton).As<INetworkRoleStats>();
            RegisterDiagnostics(builder, root);
        }

        // Network status overlay + per-battle _net.csv on every online machine (Multiplayer Connection Analysis).
        private static void RegisterDiagnostics(IContainerBuilder builder, Transform root)
        {
            builder.Register<NetworkStatsCollector>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            // The overlay only draws (OnGUI); nothing consumes it, so resolving it once creates it.
            builder.RegisterComponentOnNewGameObject<NetworkStatusOverlayView>(Lifetime.Scoped,
                nameof(NetworkStatusOverlayView)).UnderTransform(root);
            builder.RegisterBuildCallback(resolver => resolver.Resolve<NetworkStatusOverlayView>());
        }

        private static void RegisterClient(IContainerBuilder builder)
        {
            builder.Register<ClientReplicaBuffer>(Lifetime.Singleton);
            builder.Register<NetworkCommandSink>(Lifetime.Singleton).As<IPlayerCommandSink>();
            builder.Register<ClientAttackDataFactory>(Lifetime.Singleton).As<ITargetGroupFactory>();
            builder.Register<ClosedSquadronLaunchSlots>(Lifetime.Singleton).As<ISquadronLaunchSlots>();
            builder.Register<ReplicaEntitySpawner>(Lifetime.Singleton);
            builder.Register<ClientReplicationReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientTacticalMarkerReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientTacticalMarkerReplyReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientReplicatedStateReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientCombatEventReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientVisionRevealReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientShipRouteReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientUnitOrderReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientFocusFireReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientBattleRecordReceiver>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ClientBattleStartGate>(Lifetime.Singleton).As<IBattleStartGate>();
            builder.Register<ClientNetworkStats>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<OnlineBattleLifetime>(Lifetime.Singleton).AsImplementedInterfaces();
        }
    }
}
