using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Ui.Hud.Notifications;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class CaptureSiteNotifierTests
    {
        [Test]
        public void SiteWithoutFacility_IsAnnouncedAsTheDock()
        {
            var sites = new SiteEvents();
            var notifications = new Notifications();
            var notifier = new CaptureSiteNotifier(notifications, sites, AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                    "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset"),
                TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()));
            notifier.Initialize();
            try
            {
                sites.Capture(PlayerId.None, TestPlayers.Human, SiteFacilityType.None);
                sites.Capture(TestPlayers.Human, TestPlayers.Enemy, SiteFacilityType.None);
            }
            finally
            {
                notifier.LateDispose();
            }
            Assert.That(notifications.Texts, Is.EqualTo(new[]
                { "Merchant Space Dock captured", "Merchant Space Dock taken by the enemy" }));
        }

        private sealed class SiteEvents : ICaptureSiteEvents
        {
            public event Action<PlayerId, PlayerId, SiteFacilityType> SiteCaptured;
            public event Action<PlayerId, SiteFacilityType> SiteLost { add { } remove { } }
            public event Action<PlayerId, SiteFacilityType> ConstructionStarted { add { } remove { } }
            public event Action<PlayerId, SiteFacilityType> ConstructionCompleted { add { } remove { } }

            public void Capture(PlayerId previous, PlayerId owner, SiteFacilityType type) =>
                SiteCaptured?.Invoke(previous, owner, type);
        }

        private sealed class Notifications : IBattleNotifications
        {
            public List<string> Texts { get; } = new List<string>();

            public void Post(BattleNotificationPriority priority, string text, string groupKey = null,
                string groupFormat = null, string iconKey = null, Action onActivate = null) => Texts.Add(text);

            public void Hold(BattleNotificationPriority priority, string text, string key, string iconKey = null) =>
                throw new NotSupportedException();
        }
    }
}
