using EmpireAtWar.Platform.Graphics;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class LoadingFramePacingTests
    {
        private const int GAME_FRAME_RATE = 75;

        private int _savedVSyncCount;
        private int _savedFrameRate;

        [SetUp]
        public void SavePacing()
        {
            _savedVSyncCount = QualitySettings.vSyncCount;
            _savedFrameRate = Application.targetFrameRate;
        }

        [TearDown]
        public void RestorePacing()
        {
            QualitySettings.vSyncCount = _savedVSyncCount;
            Application.targetFrameRate = _savedFrameRate;
        }

        [Test]
        public void Loading_RunsWithoutVerticalSyncAboveTheGamesCap_AndReturnsTheGamesPacing()
        {
            using (var applier = new GraphicsSettingsApplier())
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = GAME_FRAME_RATE;

                applier.BeginLoading();
                Assert.That(QualitySettings.vSyncCount, Is.Zero);
                Assert.That(Application.targetFrameRate, Is.GreaterThan(GAME_FRAME_RATE));

                applier.EndLoading();
                Assert.That(QualitySettings.vSyncCount, Is.EqualTo(1));
                Assert.That(Application.targetFrameRate, Is.EqualTo(GAME_FRAME_RATE));
            }
        }

        [Test]
        public void EndLoading_WithoutALoadingScreen_ChangesNothing()
        {
            using (var applier = new GraphicsSettingsApplier())
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = GAME_FRAME_RATE;

                applier.EndLoading();

                Assert.That(QualitySettings.vSyncCount, Is.EqualTo(1));
                Assert.That(Application.targetFrameRate, Is.EqualTo(GAME_FRAME_RATE));
            }
        }
    }
}
