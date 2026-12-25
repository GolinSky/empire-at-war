using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mirror;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    // Rename safety: Mirror derives a message id from the type's full name. Renaming or moving a message changes
    // its id on the wire, so builds before and after cannot talk. Update the snapshot only with a protocol bump.
    [Category("Core")]
    public sealed class MirrorMessageIdSnapshotTests
    {

        private static readonly Dictionary<string, ushort> SNAPSHOT = new Dictionary<string, ushort>
        {
            { "EmpireAtWar.Platform.Networking.Online.Messages.BattleBeginMessage", 62684 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.BattleLoadedMessage", 4595 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.BattleStartMessage", 17135 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.BattleSynchronizedMessage", 52169 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.LobbyHelloMessage", 19502 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.LobbyLeaveMessage", 14822 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.LobbyReadyMessage", 42131 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.LobbyRejectedMessage", 2016 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.LobbySlotEditMessage", 63122 },
            { "EmpireAtWar.Platform.Networking.Online.Messages.LobbyStateMessage", 42077 },
            { "EmpireAtWar.Platform.Networking.Messages.AttackTargetMessage", 12986 },
            { "EmpireAtWar.Platform.Networking.Messages.BattleRecordMessage", 842 },
            { "EmpireAtWar.Platform.Networking.Messages.EntityDespawnMessage", 7670 },
            { "EmpireAtWar.Platform.Networking.Messages.EntityDiedMessage", 51787 },
            { "EmpireAtWar.Platform.Networking.Messages.EntityHealthMessage", 49198 },
            { "EmpireAtWar.Platform.Networking.Messages.EntityKeyframesMessage", 2811 },
            { "EmpireAtWar.Platform.Networking.Messages.EntitySpawnMessage", 31667 },
            { "EmpireAtWar.Platform.Networking.Messages.FocusFireCountMessage", 21144 },
            { "EmpireAtWar.Platform.Networking.Messages.MatchStateMessage", 27998 },
            { "EmpireAtWar.Platform.Networking.Messages.NetworkDebugStatsMessage", 16592 },
            { "EmpireAtWar.Platform.Networking.Messages.OrderFeedbackMessage", 33259 },
            { "EmpireAtWar.Platform.Networking.Messages.PlayerCommandMessage", 29581 },
            { "EmpireAtWar.Platform.Networking.Messages.PlayerEconomyFeedbackMessage", 60380 },
            { "EmpireAtWar.Platform.Networking.Messages.ReplicatedStateMessage", 46308 },
            { "EmpireAtWar.Platform.Networking.Messages.ShipAbilityEventMessage", 60675 },
            { "EmpireAtWar.Platform.Networking.Messages.ShipAbilityFireMessage", 13649 },
            { "EmpireAtWar.Platform.Networking.Messages.ShipRouteMessage", 2776 },
            { "EmpireAtWar.Platform.Networking.Messages.SuperWeaponFiredMessage", 15335 },
            { "EmpireAtWar.Platform.Networking.Messages.TacticalMarkerMessage", 64951 },
            { "EmpireAtWar.Platform.Networking.Messages.TacticalMarkerReplyMessage", 13745 },
            { "EmpireAtWar.Platform.Networking.Messages.UnitOrderStateMessage", 26287 },
            { "EmpireAtWar.Platform.Networking.Messages.VisionRevealMessage", 42587 },
            { "EmpireAtWar.Platform.Networking.Messages.WeaponTargetMessage", 47559 }
        };

        [Test]
        public void GameMessageIds_MatchTheSnapshot()
        {
            Dictionary<string, ushort> actual = MessageTypes()
                .Where(type => ProductionAssemblies.All.Contains(type.Assembly))
                .ToDictionary(type => type.FullName, IdOf);

            Assert.That(actual.Keys, Is.EquivalentTo(SNAPSHOT.Keys),
                "A message was added, removed, renamed or moved. Renames change the wire id; see W8-j.");
            foreach (KeyValuePair<string, ushort> pair in SNAPSHOT)
                Assert.That(actual[pair.Key], Is.EqualTo(pair.Value), pair.Key);
        }

        [Test]
        public void MessageIds_HaveNoCollisions()
        {
            // Every runtime message: game, Mirror and its add-ons. Editor and test assemblies hold only test fakes.
            var collisions = MessageTypes()
                .Where(type => !type.Assembly.GetName().Name.Contains("Editor") &&
                               type.Assembly != typeof(MirrorMessageIdSnapshotTests).Assembly)
                .GroupBy(IdOf)
                .Where(group => group.Count() > 1)
                .Select(group => $"{group.Key}: {string.Join(", ", group.Select(type => type.FullName))}")
                .ToList();
            Assert.That(collisions, Is.Empty);
        }

        private static IEnumerable<Type> MessageTypes()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types.Where(type => type != null).ToArray();
                }
                foreach (Type type in types)
                    if (type.IsValueType && !type.IsGenericTypeDefinition && typeof(NetworkMessage).IsAssignableFrom(type))
                        yield return type;
            }
        }

        private static ushort IdOf(Type messageType) =>
            (ushort)typeof(NetworkMessageId<>).MakeGenericType(messageType)
                .GetField(nameof(NetworkMessageId<ReadyMessage>.Id)).GetValue(null);
    }
}
