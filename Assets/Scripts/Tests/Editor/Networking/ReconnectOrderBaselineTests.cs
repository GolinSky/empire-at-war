using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Networking.Messages;
using Mirror;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Networking")]
    public sealed class ReconnectOrderBaselineTests
    {
        [TestCase(UnitOrderType.None, UnitOrderType.Move)]
        [TestCase(UnitOrderType.Move, UnitOrderType.Attack)]
        [TestCase(UnitOrderType.Move, UnitOrderType.None)]
        public void Baseline_UsesCurrentOrderBeforeNextReplicationTick(UnitOrderType previous, UnitOrderType current)
        {
            var sender = new HostUnitOrderSender(null, null, null);
            var orders =
                (Dictionary<long, (IUnitOrderReplicaFacade Orders, UnitOrderType Order, int Revision, long TargetId)>)
                typeof(HostUnitOrderSender).GetField("_sent", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(sender);
            IEntity target = current == UnitOrderType.Attack ? new TargetEntity(77) : null;
            orders.Add(42, (new OrderFacade { CurrentOrder = current, AttackTarget = target }, previous, 0,
                UnitOrderCommand.NO_TARGET));
            var messages = new List<UnitOrderStateMessage>();
            void Capture(NetworkDiagnostics.MessageInfo info)
            {
                if (info.message is UnitOrderStateMessage message) messages.Add(message);
            }

            Transport previousTransport = Transport.active;
            var transportObject = new GameObject("Reconnect baseline transport test");
            var connection = new NetworkConnectionToClient(71);
            NetworkDiagnostics.OutMessageEvent += Capture;
            try
            {
                var transport = transportObject.AddComponent<kcp2k.KcpTransport>();
                typeof(kcp2k.KcpTransport).GetField("config", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(transport, new kcp2k.KcpConfig());
                Transport.active = transport;
                sender.SendBaseline(connection);
                if (current == UnitOrderType.None) Assert.That(messages, Is.Empty);
                else
                {
                    Assert.That(messages.Count, Is.EqualTo(1));
                    Assert.That(messages[0].EntityId, Is.EqualTo(42));
                    Assert.That(messages[0].Order, Is.EqualTo(current));
                    Assert.That(messages[0].IsNewOrder, Is.False);
                    // Clients need the attack-order target for automatic ability picks (B7).
                    Assert.That(messages[0].TargetId, Is.EqualTo(target == null ? UnitOrderCommand.NO_TARGET : target.Id));
                }
            }
            finally
            {
                NetworkDiagnostics.OutMessageEvent -= Capture;
                connection.Cleanup();
                Transport.active = previousTransport;
                Object.DestroyImmediate(transportObject);
            }
        }

        private sealed class TargetEntity : IEntity
        {
            public TargetEntity(long id) => Id = id;

            public long Id { get; }
            public IEntityStatus Status => null;
            public PlayerId Owner => default;

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade => EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade) ? healthFacade :
                throw new System.NotSupportedException();

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade)) return true;

                facade = default;
                return false;
            }
        }

        private sealed class OrderFacade : IUnitOrderReplicaFacade
        {
            public UnitOrderType CurrentOrder { get; set; }
            public IEntity AttackTarget { get; set; }
            public int OrderRevision => 1;

            public void ApplyReplicaOrder(UnitOrderType order, IEntity attackTarget, bool isNewOrder)
            {
                CurrentOrder = order;
                AttackTarget = attackTarget;
            }
        }
    }
}
