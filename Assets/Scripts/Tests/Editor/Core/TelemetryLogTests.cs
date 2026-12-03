using System;
using System.IO;
using EmpireAtWar.Platform.Diagnostics.Telemetry;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class TelemetryLogTests
    {
        private const string HEADER = "time,kind";
        private const string SCENE = "TelemetryLogTests";

        private string _suffix;

        [SetUp]
        public void SetUp() => _suffix = $"_test_{Guid.NewGuid():N}.csv";

        [TearDown]
        public void TearDown()
        {
            foreach (string file in Files()) File.Delete(file);
        }

        [Test]
        public void Flush_WritesHeaderOnceThenAppendsRows()
        {
            TelemetryLog log = new TelemetryLog(_suffix, HEADER);
            log.Reset(SCENE);

            log.AppendLine("1,a");
            log.Flush();
            log.AppendLine("2,b");
            log.Flush();

            string[] files = Files();
            Assert.That(files, Has.Length.EqualTo(1));
            Assert.That(Path.GetFileName(files[0]), Does.StartWith(SCENE + "_").And.EndWith(_suffix));
            Assert.That(File.ReadAllLines(files[0]), Is.EqualTo(new[] { HEADER, "1,a", "2,b" }));
        }

        [Test]
        public void Flush_WithNoRows_CreatesNoFile()
        {
            TelemetryLog log = new TelemetryLog(_suffix, HEADER);
            log.Reset(SCENE);

            log.Flush();

            Assert.That(Files(), Is.Empty);
        }

        [Test]
        public void Reset_ClearsOwnerStateAndUnflushedRows()
        {
            int resets = 0;
            TelemetryLog log = new TelemetryLog(_suffix, HEADER, () => resets++);
            log.Reset(SCENE);
            log.AppendLine("dropped");

            log.Reset(SCENE);
            log.Flush();

            Assert.That(resets, Is.EqualTo(2));
            Assert.That(Files(), Is.Empty);
        }

        [Test]
        public void KeepNewest_OnCreatingAFile_DeletesOlderFilesWithTheSameSuffix()
        {
            Directory.CreateDirectory(TelemetryFiles.Folder);
            string oldest = Path.Combine(TelemetryFiles.Folder, "old1" + _suffix);
            string older = Path.Combine(TelemetryFiles.Folder, "old2" + _suffix);
            File.WriteAllText(oldest, HEADER);
            File.WriteAllText(older, HEADER);
            File.SetLastWriteTimeUtc(oldest, DateTime.UtcNow.AddHours(-2));
            File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddHours(-1));
            TelemetryLog log = new TelemetryLog(_suffix, HEADER, keepNewest: 2);
            log.Reset(SCENE);

            log.AppendLine("1,a");
            log.Flush();

            string[] names = Array.ConvertAll(Files(), Path.GetFileName);
            Assert.That(names, Has.Length.EqualTo(2));
            Assert.That(names, Has.None.EqualTo(Path.GetFileName(oldest)));
            Assert.That(names, Has.Some.EqualTo(Path.GetFileName(older)));
        }

        private string[] Files() =>
            Directory.Exists(TelemetryFiles.Folder)
                ? Directory.GetFiles(TelemetryFiles.Folder, "*" + _suffix)
                : Array.Empty<string>();
    }
}
