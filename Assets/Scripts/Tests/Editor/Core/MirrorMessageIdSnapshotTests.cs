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
        private const string PRODUCTION_ASSEMBLY = "Assembly-CSharp";

        private static readonly Dictionary<string, ushort> SNAPSHOT = new Dictionary<string, ushort>
        {
            { "EmpireAtWar.Services.Networking.Online.Messages.BattleBeginMessage", 41350 },
            { "EmpireAtWar.Services.Networking.Online.Messages.BattleLoadedMessage", 37387 },
            { "EmpireAtWar.Services.Networking.Online.Messages.BattleStartMessage", 48728 },
            { "EmpireAtWar.Services.Networking.Online.Messages.BattleSynchronizedMessage", 6640 },
            { "EmpireAtWar.Services.Networking.Online.Messages.LobbyHelloMessage", 40427 },
            { "EmpireAtWar.Services.Networking.Online.Messages.LobbyLeaveMessage", 36899 },
            { "EmpireAtWar.Services.Networking.Online.Messages.LobbyReadyMessage", 57954 },
            { "EmpireAtWar.Services.Networking.Online.Messages.LobbyRejectedMessage", 9638 },
            { "EmpireAtWar.Services.Networking.Online.Messages.LobbySlotEditMessage", 9098 },
            { "EmpireAtWar.Services.Networking.Online.Messages.LobbyStateMessage", 1763 },
            { "EmpireAtWar.Services.Networking.Messages.AttackTargetMessage", 57905 },
            { "EmpireAtWar.Services.Networking.Messages.BattleRecordMessage", 26152 },
            { "EmpireAtWar.Services.Networking.Messages.EntityDespawnMessage", 1966 },
            { "EmpireAtWar.Services.Networking.Messages.EntityDiedMessage", 33798 },
            { "EmpireAtWar.Services.Networking.Messages.EntityHealthMessage", 43928 },
            { "EmpireAtWar.Services.Networking.Messages.EntityKeyframesMessage", 57656 },
            { "EmpireAtWar.Services.Networking.Messages.EntitySpawnMessage", 52835 },
            { "EmpireAtWar.Services.Networking.Messages.FocusFireCountMessage", 44027 },
            { "EmpireAtWar.Services.Networking.Messages.MatchStateMessage", 19334 },
            { "EmpireAtWar.Services.Networking.Messages.NetworkDebugStatsMessage", 15437 },
            { "EmpireAtWar.Services.Networking.Messages.OrderFeedbackMessage", 45401 },
            { "EmpireAtWar.Services.Networking.Messages.PlayerCommandMessage", 41616 },
            { "EmpireAtWar.Services.Networking.Messages.PlayerEconomyFeedbackMessage", 1462 },
            { "EmpireAtWar.Services.Networking.Messages.ReplicatedStateMessage", 40488 },
            { "EmpireAtWar.Services.Networking.Messages.ShipAbilityEventMessage", 8771 },
            { "EmpireAtWar.Services.Networking.Messages.ShipAbilityFireMessage", 34332 },
            { "EmpireAtWar.Services.Networking.Messages.ShipRouteMessage", 24095 },
            { "EmpireAtWar.Services.Networking.Messages.SuperWeaponFiredMessage", 7700 },
            { "EmpireAtWar.Services.Networking.Messages.TacticalMarkerMessage", 34752 },
            { "EmpireAtWar.Services.Networking.Messages.TacticalMarkerReplyMessage", 37860 },
            { "EmpireAtWar.Services.Networking.Messages.UnitOrderStateMessage", 12266 },
            { "EmpireAtWar.Services.Networking.Messages.VisionRevealMessage", 40202 },
            { "EmpireAtWar.Services.Networking.Messages.WeaponTargetMessage", 23138 }
        };

        [Test]
        public void GameMessageIds_MatchTheSnapshot()
        {
            Dictionary<string, ushort> actual = MessageTypes()
                .Where(type => type.Assembly.GetName().Name == PRODUCTION_ASSEMBLY)
                .ToDictionary(type => type.FullName, IdOf);

            Assert.That(actual.Keys, Is.EquivalentTo(SNAPSHOT.Keys),
                "A message was added, removed, renamed or moved. Renames change the wire id; see W8-j.");
            foreach (KeyValuePair<string, ushort> pair in SNAPSHOT)
                Assert.That(actual[pair.Key], Is.EqualTo(pair.Value), pair.Key);
        }

        [Test]
        public void MessageIds_HaveNoCollisions()
        {
            // Every runtime message: game, Mirror and its add-ons. Editor assemblies hold only test fakes.
            var collisions = MessageTypes()
                .Where(type => !type.Assembly.GetName().Name.Contains("Editor"))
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
