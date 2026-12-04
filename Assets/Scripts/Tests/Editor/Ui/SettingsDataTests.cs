using EmpireAtWar.Platform.Settings;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class SettingsDataTests
    {
        [Test]
        public void FromJson_MissingSectionsKeepDefaults()
        {
            SettingsData data = SettingsData.FromJson("{}");

            Assert.That(data.SchemaVersion, Is.EqualTo(SettingsData.CURRENT_SCHEMA_VERSION));
            Assert.That(data.Display.WindowMode, Is.EqualTo(DisplayWindowMode.Borderless));
            Assert.That(data.Display.UsesDesktopResolution, Is.True);
            Assert.That(data.Audio.MasterVolume, Is.EqualTo(1f));
            Assert.That(data.Audio.MuteWhenUnfocused, Is.True);
            Assert.That(data.Camera.EdgeScrolling, Is.True);
            Assert.That(data.Gameplay.AutoPowerAbilities, Is.True);
            Assert.That(data.Input.BindingOverridesJson, Is.Empty);
        }

        [Test]
        public void SquadModifierDefaultsToControlAndPersistsIndependentlyOfBindings()
        {
            SettingsData original = SettingsData.FromJson("{}");
            Assert.That(original.Input.ControlGroupModifier, Is.EqualTo(ControlGroupModifier.Ctrl));
            SettingsData changed = original.Clone();
            changed.Input.ControlGroupModifier = ControlGroupModifier.Command;
            Assert.That(changed.Matches(original), Is.False);
            Assert.That(changed.Clone().Input.ControlGroupModifier, Is.EqualTo(ControlGroupModifier.Command));
            Assert.That(changed.Input.BindingOverridesJson, Is.Empty);
        }

        [Test]
        public void Diagnostics_OldSettingsDefaultOnAndAnExplicitOffSurvivesClone()
        {
            SettingsData old = SettingsData.FromJson("{\"schemaVersion\":1}");
            Assert.That(old.Diagnostics.WriteBattleLogFiles, Is.True, "Settings saved before the group keep logs on.");
            Assert.That(old.Diagnostics.DetailedConsoleLogs, Is.True);

            SettingsData changed = old.Clone();
            changed.Diagnostics.WriteBattleLogFiles = false;
            Assert.That(changed.Matches(old), Is.False);
            SettingsData reloaded = SettingsData.FromJson(changed.ToJson());
            Assert.That(reloaded.Diagnostics.WriteBattleLogFiles, Is.False);
            Assert.That(reloaded.Diagnostics.DetailedConsoleLogs, Is.True);
        }

        [Test]
        public void Gameplay_ExplicitFalseSurvivesCloneAndOldEmptySectionDefaultsOn()
        {
            SettingsData disabled = SettingsData.FromJson("{\"gameplay\":{\"autoPowerAbilities\":false}}");

            Assert.That(disabled.Gameplay.AutoPowerAbilities, Is.False);
            Assert.That(disabled.Clone().Gameplay.AutoPowerAbilities, Is.False);
            Assert.That(SettingsData.FromJson("{\"gameplay\":{}}").Gameplay.AutoPowerAbilities, Is.True);
        }

        [Test]
        public void ShowFps_DefaultsOnAndExplicitFalseSurvivesClone()
        {
            Assert.That(SettingsData.FromJson("{\"gameplay\":{}}").Gameplay.ShowFps, Is.True);

            SettingsData disabled = SettingsData.FromJson("{\"gameplay\":{\"showFps\":false}}");

            Assert.That(disabled.Gameplay.ShowFps, Is.False);
            Assert.That(disabled.Clone().Gameplay.ShowFps, Is.False);
            Assert.That(disabled.Matches(SettingsData.FromJson("{}")), Is.False);
        }

        [Test]
        public void FromJson_IgnoresUnknownFields()
        {
            SettingsData data = SettingsData.FromJson(
                "{\"removedSection\":{\"value\":3},\"camera\":{\"panSpeedMultiplier\":2.0,\"oldField\":true}}");

            Assert.That(data.Camera.PanSpeedMultiplier, Is.EqualTo(2f));
        }

        [Test]
        public void FromJson_SanitizesOutOfRangeValues()
        {
            SettingsData data = SettingsData.FromJson(
                "{\"display\":{\"windowMode\":\"Bogus\",\"width\":-5,\"height\":900}," +
                "\"graphics\":{\"frameRateLimit\":-30}," +
                "\"audio\":{\"masterVolume\":2.5,\"musicVolume\":-1.0}," +
                "\"camera\":{\"panSpeedMultiplier\":10.0,\"zoomSpeedMultiplier\":0.01}}");

            Assert.That(data.Display.WindowMode, Is.EqualTo(DisplayWindowMode.Borderless));
            Assert.That(data.Display.UsesDesktopResolution, Is.True);
            Assert.That(data.Graphics.FrameRateLimit, Is.EqualTo(GraphicsSettingsData.UNLIMITED_FRAME_RATE));
            Assert.That(data.Audio.MasterVolume, Is.EqualTo(1f));
            Assert.That(data.Audio.MusicVolume, Is.EqualTo(0f));
            Assert.That(data.Camera.PanSpeedMultiplier, Is.EqualTo(CameraSettingsData.MAX_SPEED_MULTIPLIER));
            Assert.That(data.Camera.ZoomSpeedMultiplier, Is.EqualTo(CameraSettingsData.MIN_SPEED_MULTIPLIER));
        }

        [Test]
        public void FromJson_UnknownAntiAliasingFallsBackToSmaa()
        {
            SettingsData data = SettingsData.FromJson("{\"graphics\":{\"antiAliasing\":99}}");

            Assert.That(data.Graphics.AntiAliasing, Is.EqualTo(GraphicsAntiAliasing.Smaa));
        }

        [Test]
        public void Clone_IsIndependentAndMatchesUntilEdited()
        {
            SettingsData original = new SettingsData();
            SettingsData clone = original.Clone();

            Assert.That(clone.Matches(original), Is.True);

            clone.Audio.SfxVolume = 0.5f;

            Assert.That(clone.Matches(original), Is.False);
            Assert.That(original.Audio.SfxVolume, Is.EqualTo(1f));
        }

        [Test]
        public void Matches_DetectsEditsInEverySection()
        {
            SettingsData saved = new SettingsData();

            SettingsData display = saved.Clone();
            display.Display.WindowMode = DisplayWindowMode.Windowed;
            SettingsData graphics = saved.Clone();
            graphics.Graphics.VSync = true;
            SettingsData audio = saved.Clone();
            audio.Audio.MuteWhenUnfocused = false;
            SettingsData camera = saved.Clone();
            camera.Camera.InvertZoom = true;
            SettingsData input = saved.Clone();
            input.Input.BindingOverridesJson = "{}";

            SettingsData gameplay = saved.Clone();
            gameplay.Gameplay.AutoPowerAbilities = false;
            SettingsData antiAliasing = saved.Clone();
            antiAliasing.Graphics.AntiAliasing = GraphicsAntiAliasing.Msaa4;

            foreach (SettingsData edited in new[] { display, graphics, audio, camera, input, gameplay, antiAliasing })
            {
                Assert.That(edited.Matches(saved), Is.False);
            }
        }

        [Test]
        public void ToJson_RoundTripsValues()
        {
            SettingsData data = new SettingsData();
            data.Display.WindowMode = DisplayWindowMode.ExclusiveFullscreen;
            data.Display.SetResolution(1920, 1080);
            data.Display.SetRefreshRate(60000, 1001);
            data.Display.SetMonitor("Same-name display", 1);
            data.Graphics.QualityPreset = "Balanced";
            data.Audio.VoiceVolume = 0.25f;
            data.Camera.ZoomSpeedMultiplier = 1.5f;
            data.Gameplay.AutoPowerAbilities = false;

            Assert.That(SettingsData.FromJson(data.ToJson()).Matches(data), Is.True);
        }

        [Test]
        public void FromJson_LegacyDisplayDefaultsToCurrentMonitorAndRefreshRate()
        {
            SettingsData data = SettingsData.FromJson(
                "{\"display\":{\"windowMode\":\"Windowed\",\"width\":1280,\"height\":720}}");

            Assert.That(data.Display.Width, Is.EqualTo(1280));
            Assert.That(data.Display.RefreshNumerator, Is.Zero);
            Assert.That(data.Display.RefreshDenominator, Is.Zero);
            Assert.That(data.Display.MonitorName, Is.Empty);
            Assert.That(data.Display.MonitorIndex, Is.Zero);
        }

        [TestCase(0u, 1u)]
        [TestCase(144u, 0u)]
        public void DisplaySanitize_PartialRefreshRateBecomesMonitorDefault(uint numerator, uint denominator)
        {
            DisplaySettingsData data = new DisplaySettingsData();
            data.SetRefreshRate(numerator, denominator);
            data.SetMonitor(null, -1);
            data.Sanitize();

            Assert.That(data.RefreshNumerator, Is.Zero);
            Assert.That(data.RefreshDenominator, Is.Zero);
            Assert.That(data.MonitorName, Is.Empty);
            Assert.That(data.MonitorIndex, Is.Zero);
        }

        [Test]
        public void DisplaySanitize_PlatformModesRejectExclusiveAndKeepNativeFullscreen()
        {
            DisplayWindowMode[] macModes = { DisplayWindowMode.Windowed, DisplayWindowMode.Borderless,
                DisplayWindowMode.MaximizedWindow };
            DisplaySettingsData data = new DisplaySettingsData { WindowMode = DisplayWindowMode.ExclusiveFullscreen };
            data.Sanitize(macModes);
            Assert.That(data.WindowMode, Is.EqualTo(DisplayWindowMode.Borderless));

            data.WindowMode = DisplayWindowMode.MaximizedWindow;
            data.Sanitize(macModes);
            Assert.That(data.WindowMode, Is.EqualTo(DisplayWindowMode.MaximizedWindow));
        }

        [Test]
        public void DisplayClone_PreservesRefreshAndMonitorAndDetectsEachEdit()
        {
            DisplaySettingsData original = new DisplaySettingsData();
            original.SetRefreshRate(60000, 1001);
            original.SetMonitor("Identical panels", 1);
            DisplaySettingsData clone = original.Clone();
            Assert.That(clone.Matches(original), Is.True);

            clone.SetRefreshRate(60000, 1000);
            Assert.That(clone.Matches(original), Is.False);
            clone = original.Clone();
            clone.SetRefreshRate(144000, 1001);
            Assert.That(clone.Matches(original), Is.False);
            clone = original.Clone();
            clone.SetMonitor("Identical panels", 0);
            Assert.That(clone.Matches(original), Is.False);
            clone = original.Clone();
            clone.SetMonitor("Other panel", 1);
            Assert.That(clone.Matches(original), Is.False);
            Assert.That(original.RefreshNumerator, Is.EqualTo(60000));
            Assert.That(original.RefreshDenominator, Is.EqualTo(1001));
            Assert.That(original.MonitorName, Is.EqualTo("Identical panels"));
            Assert.That(original.MonitorIndex, Is.EqualTo(1));
        }
    }
}
