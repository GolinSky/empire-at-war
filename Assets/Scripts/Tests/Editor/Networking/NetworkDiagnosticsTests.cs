using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Services.Networking;
using EmpireAtWar.Services.Networking.Diagnostics;
using EmpireAtWar.Services.Networking.Messages;
using EmpireAtWar.ViewComponents.Weapon;
using NUnit.Framework;
using Steamworks;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Networking")]
    public sealed class NetworkDiagnosticsTests
    {
        private const float TOLERANCE = 0.001f;

        [Test]
        public void KeyframeTrack_PredictsOnlyPastItsNewestKeyframe()
        {
            var track = new ClientKeyframeTrack();
            track.Add(1.0, new EntityMotion(Vector3.zero, 0f, 10f, 0f, 0f));

            Assert.That(track.TryPredict(1.0, out _), Is.False);
            Assert.That(track.TryPredict(0.5, out _), Is.False);
            Assert.That(track.TryPredict(1.5, out EntityMotion predicted), Is.True);
            // Heading 0 = +Z: half a second at 10 m/s.
            Assert.That(predicted.Position.z, Is.EqualTo(5f).Within(TOLERANCE));
        }

        [Test]
        public void ReplicaStats_CorrectionMeanAndMax_FollowRecordedErrors()
        {
            var stats = new ClientReplicaStats();
            var predicted = new EntityMotion(Vector3.zero, 10f, 0f, 0f, 0f);

            stats.RecordCorrection(new EntityMotion(new Vector3(3f, 0f, 4f), 10f, 0f, 0f, 0f), predicted);
            stats.RecordCorrection(new EntityMotion(new Vector3(1f, 0f, 0f), 350f, 0f, 0f, 0f), predicted);

            Assert.That(stats.Corrections, Is.EqualTo(2));
            Assert.That(stats.PositionErrorMax, Is.EqualTo(5f).Within(TOLERANCE));
            Assert.That(stats.PositionErrorSum / stats.Corrections, Is.EqualTo(3f).Within(TOLERANCE));
            // 350° vs 10° is a 20° wrap-around difference, not 340°.
            Assert.That(stats.HeadingErrorMax, Is.EqualTo(20f).Within(TOLERANCE));

            stats.ResetWindow();
            Assert.That(stats.Corrections, Is.Zero);
            Assert.That(stats.PositionErrorMax, Is.Zero);
        }

        [Test]
        public void ReplicaStats_CountsChunksMissingFromAPartlyReceivedTick()
        {
            var stats = new ClientReplicaStats();
            stats.RecordChunk(10, 3, 69);
            stats.RecordChunk(10, 3, 69);
            stats.RecordChunk(11, 1, 5);
            // A late chunk of an older tick counts as received traffic but never as loss.
            stats.RecordChunk(10, 3, 69);
            stats.RecordChunk(12, 2, 10);

            Assert.That(stats.LostChunks, Is.EqualTo(1));
            Assert.That(stats.Chunks, Is.EqualTo(5));
            Assert.That(stats.Keyframes, Is.EqualTo(69 * 3 + 5 + 10));
        }

        [Test]
        public void ReplicaStats_CountsEachUnderrunOnce()
        {
            var stats = new ClientReplicaStats();
            stats.RecordFrame(0.15);
            stats.RecordFrame(-0.01);
            stats.RecordFrame(-0.02);
            stats.RecordFrame(0.1);
            stats.RecordFrame(-0.01);

            Assert.That(stats.Underruns, Is.EqualTo(2));
            Assert.That(stats.TimelineDelay, Is.EqualTo(-0.01).Within(TOLERANCE));
        }

        [Test]
        public void StatsRow_KeepsColumnOrderAcrossWindows()
        {
            var row = new NetworkStatsRow();
            row.Begin();
            row.Set("a", 1);
            row.Set("b", 2);
            row.End();

            row.Begin();
            row.Set("a", 3);
            Assert.Throws<InvalidOperationException>(() => row.Set("c", 4));

            row.Begin();
            row.Set("a", 5);
            Assert.Throws<InvalidOperationException>(() => row.End());
        }

        [Test]
        public void CsvWriter_WritesHeaderOnceAndLeavesMissingValuesEmpty()
        {
            var text = new StringWriter();
            var comments = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("role", "Client") };
            var writer = new NetworkStatsCsvWriter(text, comments);
            var row = new NetworkStatsRow();

            for (int second = 1; second <= 2; second++)
            {
                row.Begin();
                row.Set("fps", 60 * second);
                row.Set("rtt_ms", second == 1 ? double.NaN : 42.5);
                row.End();
                writer.Write(second, row);
            }

            string[] lines = text.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.That(lines, Is.EqualTo(new[] { "# role,Client", "time_s,fps,rtt_ms", "1.0,60,", "2.0,120,42.5" }));
        }

        [Test]
        public void StatusModel_StaysHiddenOffline()
        {
            var offline = new NetworkStatusModel(false);
            offline.SetVisible(true);
            Assert.That(offline.IsVisible, Is.False);

            var online = new NetworkStatusModel(true);
            online.SetVisible(true);
            Assert.That(online.IsVisible, Is.True);
        }

        [Test]
        public void TrafficCounter_CountsEveryCopyAndResetsPerWindow()
        {
            using var traffic = new NetworkTrafficCounter();
            traffic.RecordOut(typeof(EntityKeyframesMessage), 3, 100);
            traffic.RecordOut(typeof(EntityKeyframesMessage), 1, 50);
            traffic.RecordIn(typeof(EntityHealthMessage), 1, 20);

            Assert.That(traffic.OutMessages, Is.EqualTo(4));
            Assert.That(traffic.OutBytes, Is.EqualTo(350));
            Assert.That(traffic.InMessages, Is.EqualTo(1));
            Assert.That(traffic.InBytes, Is.EqualTo(20));
            MessageTraffic keyframes = traffic.Get(typeof(EntityKeyframesMessage));
            Assert.That(keyframes.OutMessages, Is.EqualTo(4));
            Assert.That(keyframes.OutBytes, Is.EqualTo(350));
            Assert.That(keyframes.InMessages, Is.Zero);

            traffic.ResetWindow();
            Assert.That(traffic.OutBytes, Is.Zero);
            Assert.That(traffic.InMessages, Is.Zero);
            Assert.That(keyframes.OutMessages, Is.Zero, "Per-type counters restart with the window too.");
        }

        [Test]
        public void SteamLinks_KeepWorstLinkAndSumTraffic()
        {
            var steam = new SteamLinkAggregate();
            var row = new NetworkStatsRow();
            steam.Reset();
            steam.Add(Status(ping: 40, quality: 0.99f, outBytes: 1000f, pending: 10));
            steam.Add(Status(ping: 120, quality: 0.9f, outBytes: 500f, pending: 300));
            row.Begin();
            steam.WriteTo(row);
            row.End();

            Assert.That(Value(row, "steam_links"), Is.EqualTo(2));
            Assert.That(Value(row, "steam_ping_ms"), Is.EqualTo(120));
            Assert.That(Value(row, "steam_quality_local"), Is.EqualTo(0.9).Within(TOLERANCE));
            Assert.That(Value(row, "steam_out_Bps"), Is.EqualTo(1500));
            Assert.That(Value(row, "steam_pending_reliable_B"), Is.EqualTo(300));

            steam.Reset();
            row.Begin();
            steam.WriteTo(row);
            row.End();
            Assert.That(Value(row, "steam_links"), Is.Zero);
            Assert.That(double.IsNaN(Value(row, "steam_ping_ms")), "Direct IP links leave Steam columns empty.");
        }

        [Test]
        public void SquadronDrift_ReportsMeanMaxAndSquadronsBeyondLoiter()
        {
            var drift = new SquadronDriftStats();
            Assert.That(double.IsNaN(drift.Mean));

            drift.Add(10f, 18f);
            drift.Add(50f, 18f);
            drift.Add(30f, 40f);

            Assert.That(drift.Count, Is.EqualTo(3));
            Assert.That(drift.Mean, Is.EqualTo(30.0).Within(TOLERANCE));
            Assert.That(drift.Max, Is.EqualTo(50f).Within(TOLERANCE));
            Assert.That(drift.BeyondLoiter, Is.EqualTo(1));

            drift.Reset();
            Assert.That(drift.Count, Is.Zero);
            Assert.That(drift.BeyondLoiter, Is.Zero);
        }

        [Test]
        public void PoolStats_SplitsShipAndFighterMissingVisualsAndListsStarvingPools()
        {
            var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
            WeaponProfile profile = WeaponProfileFactory.Create(new WeaponDefinition(), weapons.GetFamily(WeaponFamily.Torpedo),
                weapons.GetCaliber(WeaponCaliber.Medium), weapons.GetMount(WeaponMount.Single));
            var prewarmer = new ShotPoolPrewarmer(null);
            var ship = (ShotEffectPool)prewarmer.CreateVisuals(profile, null, null, 1000);
            var fighter = (ShotEffectPool)prewarmer.CreateVisuals(profile, null, null, 1000, true);
            try
            {
                // Empty pools: every shot fires undrawn and asks for growth.
                for (int i = 0; i < 2; i++) ship.Play(null, null, Vector3.zero, false, null, 0f);
                for (int i = 0; i < 3; i++) fighter.Play(null, null, Vector3.zero, false, null, 0f);

                var stats = new ShotPoolStats();
                var row = new NetworkStatsRow();
                var details = new List<string>();
                row.Begin();
                stats.Collect(prewarmer.Caches, 1f, row, details);
                row.End();

                Assert.That(Value(row, "pool_pending_visuals"), Is.EqualTo(5));
                Assert.That(Value(row, "pool_ships_pending"), Is.EqualTo(2));
                Assert.That(Value(row, "pool_fighters_pending"), Is.EqualTo(3));
                Assert.That(Value(row, "pool_skipped_visuals_s"), Is.EqualTo(5));
                Assert.That(Value(row, "pool_starving"), Is.EqualTo(2));
                Assert.That(stats.StarvingPools.Count, Is.EqualTo(2));
                Assert.That(stats.StarvingPools[0].IsFighters, Is.True, "Most skipped shots first.");
                Assert.That(details.Count, Is.EqualTo(2));

                // Growth serves the demand; the next window has nothing skipped or pending.
                for (int tick = 0; tick < 100 && PendingDemand(prewarmer) > 0; tick++) prewarmer.Tick();
                details.Clear();
                row.Begin();
                stats.Collect(prewarmer.Caches, 1f, row, details);
                row.End();
                Assert.That(Value(row, "pool_starving"), Is.Zero);
                Assert.That(Value(row, "pool_skipped_visuals_s"), Is.Zero);
                Assert.That(stats.StarvingPools, Is.Empty);
            }
            finally { prewarmer.Clear(); }
        }

        private static int PendingDemand(ShotPoolPrewarmer prewarmer)
        {
            int pending = 0;
            foreach (ShotEffectCache cache in prewarmer.Caches) pending += cache.PendingDemand;
            return pending;
        }

        [Test]
        public void StatsFiles_SecondInstanceInTheSameSecondGetsItsOwnFiles()
        {
            string folder = Path.Combine(Path.GetTempPath(), "EawNetStats_" + Guid.NewGuid().ToString("N"));
            var comments = new List<KeyValuePair<string, string>>();
            NetworkStatsFiles first = NetworkStatsFiles.Open(folder, "Battle_20261122_120000_Client", comments);
            NetworkStatsFiles second = NetworkStatsFiles.Open(folder, "Battle_20261122_120000_Client", comments);
            try
            {
                Assert.That(first.IsWriting && second.IsWriting);
                Assert.That(Path.GetFileName(second.StatsPath), Is.EqualTo("Battle_20261122_120000_Client_2_net.csv"));

                first.WritePool(1.0, new ShotPoolSample("Laser,Red", false, 4, 3, 10, 12, 2));
                first.WriteLink(1.0, new NetworkLinkSample("Host", 42.0, false, default));
                first.Flush();
            }
            finally
            {
                first.Dispose();
                second.Dispose();
            }

            try
            {
                string[] pools = File.ReadAllLines(Path.Combine(folder, "Battle_20261122_120000_Client_pools.csv"));
                Assert.That(pools[0].Split(',').Length, Is.EqualTo(pools[1].Split(',').Length));
                Assert.That(pools[1], Is.EqualTo("1.0,Laser Red,ships,4,3,10,12,2"));
                string[] links = File.ReadAllLines(Path.Combine(folder, "Battle_20261122_120000_Client_links.csv"));
                Assert.That(links[1].Split(',').Length, Is.EqualTo(links[0].Split(',').Length),
                    "A direct IP link still fills every column.");
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public void StatsFiles_UncreatableFolderDisablesTheCsvWithOneError()
        {
            // A file where the folder should be: Directory.CreateDirectory fails with IOException.
            string blocker = Path.GetTempFileName();
            try
            {
                LogAssert.Expect(LogType.Error, new Regex("Battle network CSV disabled"));
                NetworkStatsFiles files = NetworkStatsFiles.Open(blocker, "Battle", new List<KeyValuePair<string, string>>());

                Assert.That(files.IsWriting, Is.False);
                Assert.That(files.StatsPath, Is.Null);
                var row = new NetworkStatsRow();
                row.Begin();
                row.Set("fps", 60);
                row.End();
                files.WriteStats(1.0, row);
                files.Dispose();
            }
            finally { File.Delete(blocker); }
        }

        [Test]
        public void ClientStats_KeepsTheSameColumnsBeforeHostStatsAndSquadronsArrive()
        {
            var stats = new ClientNetworkStats(new ClientReplicaBuffer(), new EntityLocator());
            var row = new NetworkStatsRow();
            var details = new List<string>();
            var links = new List<NetworkLinkSample>();
            var slowShips = new List<SlowShipSample>();

            for (int window = 0; window < 2; window++)
            {
                row.Begin();
                stats.Collect(row, details, links, slowShips, new NetworkStatsWindow(1f, 60f, 10f));
                row.End();
            }

            Assert.That(Value(row, "squadrons"), Is.Zero);
            Assert.That(Value(row, "squadron_keyframes_s"), Is.Zero);
            Assert.That(double.IsNaN(Value(row, "squadron_drift_max_m")));
            Assert.That(double.IsNaN(Value(row, "host_fps")));
            Assert.That(Value(row, "ships_speed_measured"), Is.Zero);
            Assert.That(double.IsNaN(Value(row, "ship_speed_ratio_min")));
            Assert.That(links.Count, Is.EqualTo(2), "One host link per window.");
            Assert.That(links[0].Label, Is.EqualTo("Host"));
            Assert.That(slowShips, Is.Empty, "Clients run no ship movement.");
        }

        [Test]
        public void HostShipSpeed_KeepsTheSameColumnsWithNoShips()
        {
            var stats = new HostShipSpeedStats(new EntityLocator());
            var row = new NetworkStatsRow();
            var slowShips = new List<SlowShipSample>();

            for (int window = 0; window < 2; window++)
            {
                row.Begin();
                stats.Collect(row, slowShips);
                row.End();
            }

            Assert.That(Value(row, "ships_moving"), Is.Zero);
            Assert.That(Value(row, "ships_slow"), Is.Zero);
            Assert.That(Value(row, "slow_other"), Is.Zero);
            Assert.That(slowShips, Is.Empty);
        }

        [Test]
        public void SlowShip_OnlyAMovingShipBelowTheRatioIsSlow()
        {
            Assert.That(SlowShipClassifier.IsSlow(Speed(current: 10f)), Is.True);
            Assert.That(SlowShipClassifier.IsSlow(Speed(current: 40f)), Is.False);
            Assert.That(SlowShipClassifier.IsSlow(Speed(current: 0f, moving: false)), Is.False, "Idle or arriving.");
        }

        [Test]
        public void SlowShip_NamesEveryLimitThatHolds()
        {
            Assert.That(SlowShipClassifier.Classify(Speed(cap: 20f), false), Is.EqualTo(SlowShipCause.Pace));
            Assert.That(SlowShipClassifier.Classify(Speed(engine: 0.5f), false), Is.EqualTo(SlowShipCause.Engine));
            Assert.That(SlowShipClassifier.Classify(Speed(turning: true), false), Is.EqualTo(SlowShipCause.Turn));
            Assert.That(SlowShipClassifier.Classify(Speed(ion: true), false), Is.EqualTo(SlowShipCause.EnemyEffect));
            Assert.That(SlowShipClassifier.Classify(Speed(multiplier: 0.5f), true), Is.EqualTo(SlowShipCause.Ability));
            Assert.That(SlowShipClassifier.Classify(Speed(multiplier: 0.5f), false), Is.EqualTo(SlowShipCause.EnemyEffect),
                "Slowed with no own ability active: tractor beam or super weapon.");
            Assert.That(SlowShipClassifier.Classify(Speed(engine: 0.5f, cap: 10f), false),
                Is.EqualTo(SlowShipCause.Engine | SlowShipCause.Pace));
            Assert.That(SlowShipClassifier.Classify(Speed(), false), Is.EqualTo(SlowShipCause.Other), "Accelerating.");
        }

        [Test]
        public void SlowShip_PaceCapAboveOwnSpeedIsNotPace()
        {
            // A damaged ship sets the group pace itself: its cap is its own speed or higher.
            Assert.That(SlowShipClassifier.Classify(Speed(engine: 0.5f, cap: 25f), false), Is.EqualTo(SlowShipCause.Engine));
        }

        [Test]
        public void ShipSpeedRatio_ComparesDisplayedDistanceWithHostSpeed()
        {
            var ratio = new ClientShipSpeedRatio();
            var host = new EntityMotion(Vector3.zero, 0f, 20f, 0f, 0f);

            ratio.Begin();
            ratio.Add(1, Vector3.zero, host, 1f);
            ratio.End();
            Assert.That(ratio.Count, Is.Zero, "The first window only records the start.");

            ratio.Begin();
            ratio.Add(1, new Vector3(0f, 0f, 10f), host, 1f);
            ratio.End();
            Assert.That(ratio.Count, Is.EqualTo(1));
            Assert.That(ratio.Mean, Is.EqualTo(0.5).Within(TOLERANCE), "10 m shown in 1 s at a host speed of 20 m/s.");
            Assert.That(ratio.Min, Is.EqualTo(0.5).Within(TOLERANCE));
        }

        [Test]
        public void ShipSpeedRatio_SkipsTurningSlowAndUnseenShips()
        {
            var ratio = new ClientShipSpeedRatio();
            var turning = new EntityMotion(Vector3.zero, 0f, 20f, ClientShipSpeedRatio.MAX_TURN_RATE + 1f, 0f);
            var crawling = new EntityMotion(Vector3.zero, 0f, ClientShipSpeedRatio.MIN_HOST_SPEED - 1f, 0f, 0f);
            var straight = new EntityMotion(Vector3.zero, 0f, 20f, 0f, 0f);

            ratio.Begin();
            ratio.Add(1, Vector3.zero, turning, 1f);
            ratio.Add(2, Vector3.zero, crawling, 1f);
            ratio.Add(3, Vector3.zero, straight, 1f);
            ratio.End();
            ratio.Begin();
            ratio.Add(1, Vector3.forward * 20f, turning, 1f);
            ratio.Add(2, Vector3.forward * 4f, crawling, 1f);
            ratio.End();
            ratio.Begin();
            ratio.Add(3, Vector3.forward * 20f, straight, 1f);
            ratio.End();

            Assert.That(ratio.Count, Is.Zero, "Ship 3 was missing one window, so its start was dropped.");
            Assert.That(double.IsNaN(ratio.Min));
        }

        [Test]
        public void StatsFiles_SpeedCsvAppearsWithTheFirstSlowShip()
        {
            string folder = Path.Combine(Path.GetTempPath(), "EawNetStats_" + Guid.NewGuid().ToString("N"));
            NetworkStatsFiles files = NetworkStatsFiles.Open(folder, "Battle_Host", new List<KeyValuePair<string, string>>());
            string speedPath = Path.Combine(folder, "Battle_Host_speed.csv");
            try
            {
                files.Flush();
                Assert.That(File.Exists(speedPath), Is.False, "No slow ship, no speed file.");
                files.WriteSlowShip(2.0, new SlowShipSample(7, "Player 1", "Frigate", Speed(engine: 0.5f, cap: 10f),
                    "Move", "BoostEnginePower;Assault", SlowShipCause.Engine | SlowShipCause.Pace));
                files.Flush();
            }
            finally { files.Dispose(); }

            try
            {
                string[] lines = File.ReadAllLines(speedPath);
                Assert.That(lines.Length, Is.EqualTo(2));
                string[] header = lines[0].Split(',');
                string[] cells = lines[1].Split(',');
                Assert.That(cells.Length, Is.EqualTo(header.Length));
                Assert.That(cells[Array.IndexOf(header, "causes")], Is.EqualTo("Pace;Engine"));
                Assert.That(cells[Array.IndexOf(header, "active_abilities")], Is.EqualTo("BoostEnginePower;Assault"));
                Assert.That(cells[Array.IndexOf(header, "speed_cap")], Is.EqualTo("10"));
            }
            finally { Directory.Delete(folder, true); }
        }

        private static ShipSpeedSample Speed(float current = 10f, bool moving = true, float engine = 1f,
            float multiplier = 1f, float cap = float.PositiveInfinity, bool turning = false, bool ion = false) =>
            new ShipSpeedSample(50f, engine, multiplier, cap, current, moving, turning, ion, false);

        private static SteamNetConnectionRealTimeStatus_t Status(int ping, float quality, float outBytes, int pending) =>
            new SteamNetConnectionRealTimeStatus_t
            {
                m_nPing = ping,
                m_flConnectionQualityLocal = quality,
                m_flConnectionQualityRemote = quality,
                m_flOutBytesPerSec = outBytes,
                m_nSendRateBytesPerSecond = 100000,
                m_cbPendingReliable = pending
            };

        private static double Value(NetworkStatsRow row, string name)
        {
            for (int i = 0; i < row.Count; i++)
                if (row.GetName(i) == name) return row.GetValue(i);
            throw new ArgumentException($"No column '{name}'.");
        }
    }
}
