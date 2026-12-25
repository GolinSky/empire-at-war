using System;
using System.Collections.Generic;
using EmpireAtWar.Game.DevBattles;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class ScenarioArgumentsTests
    {
        [Test]
        public void WithoutScenario_NothingIsStarted()
        {
            Assert.That(ScenarioArguments.TryParse(new[] { "EmpireAtWar.exe", "-screen-width", "1600" }, out _), Is.False);
        }

        [Test]
        public void ScenarioAndOutFolder_AreReadAmongPlayerArguments()
        {
            string[] commandLine =
            {
                "EmpireAtWar.exe", ScenarioArguments.OUT_ARGUMENT, "C:/out folder", "-logFile", "player.log",
                ScenarioArguments.SCENARIO_ARGUMENT, "C:/scenario.json"
            };

            Assert.That(ScenarioArguments.TryParse(commandLine, out ScenarioArguments arguments), Is.True);
            Assert.That(arguments.ScenarioPath, Is.EqualTo("C:/scenario.json"));
            Assert.That(arguments.OutFolder, Is.EqualTo("C:/out folder"));
        }

        [Test]
        public void ScenarioWithoutItsValues_Throws()
        {
            Assert.Throws<ArgumentException>(() => ScenarioArguments.TryParse(
                new[] { ScenarioArguments.SCENARIO_ARGUMENT, "C:/scenario.json" }, out _));
            Assert.Throws<ArgumentException>(() => ScenarioArguments.TryParse(
                new[] { ScenarioArguments.OUT_ARGUMENT, "C:/out", ScenarioArguments.SCENARIO_ARGUMENT }, out _));
        }

        [Test]
        public void ScenarioAlone_IsNoTourAndKeepsTheBattleCapture()
        {
            ScenarioArguments arguments = Parse();

            Assert.That(arguments.IsLoadingTour, Is.False);
            Assert.That(arguments.IsBattleCaptureEnabled, Is.True);
        }

        [Test]
        public void TourSwitches_AreRead()
        {
            ScenarioArguments arguments = Parse(ScenarioArguments.LOADING_TOUR_ARGUMENT, "12",
                ScenarioArguments.SETUP_WAIT_ARGUMENT, "0", ScenarioArguments.FRAME_CAP_ARGUMENT, "0",
                ScenarioArguments.BATTLE_CAPTURE_ARGUMENT, "0", ScenarioArguments.LAUNCH_ARGUMENT, "1798000000123");

            Assert.That(arguments.IsLoadingTour, Is.True);
            Assert.That(arguments.LoadingTourCycles, Is.EqualTo(12));
            Assert.That(arguments.SetupWaitMs, Is.Zero);
            Assert.That(arguments.FrameCap, Is.EqualTo(ScenarioArguments.UNCAPPED));
            Assert.That(arguments.IsBattleCaptureEnabled, Is.False);
            Assert.That(arguments.LaunchUtcMs, Is.EqualTo(1798000000123L));
            Assert.That(arguments.Switches, Has.Length.EqualTo(7).And.Member("--eaw-loading-tour 12"));
        }

        [Test]
        public void TourWithoutTimingSwitches_UsesTheDefaults()
        {
            ScenarioArguments arguments = Parse(ScenarioArguments.LOADING_TOUR_ARGUMENT, "2",
                ScenarioArguments.LAUNCH_ARGUMENT, "1");

            Assert.That(arguments.SetupWaitMs, Is.EqualTo(3000));
            Assert.That(arguments.FrameCap, Is.EqualTo(60));
        }

        [Test]
        public void TourWithoutScenarioCyclesOrLaunchTime_Throws()
        {
            Assert.Throws<ArgumentException>(() => ScenarioArguments.TryParse(
                new[] { ScenarioArguments.LOADING_TOUR_ARGUMENT, "2", ScenarioArguments.LAUNCH_ARGUMENT, "1" }, out _));
            Assert.Throws<ArgumentException>(() => Parse(ScenarioArguments.LOADING_TOUR_ARGUMENT, "0",
                ScenarioArguments.LAUNCH_ARGUMENT, "1"));
            Assert.Throws<ArgumentException>(() => Parse(ScenarioArguments.LOADING_TOUR_ARGUMENT, "-1",
                ScenarioArguments.LAUNCH_ARGUMENT, "1"));
            Assert.Throws<ArgumentException>(() => Parse(ScenarioArguments.LOADING_TOUR_ARGUMENT, "2"));
        }

        private static ScenarioArguments Parse(params string[] tourSwitches)
        {
            var commandLine = new List<string>
            {
                "EmpireAtWar.exe", ScenarioArguments.SCENARIO_ARGUMENT, "C:/scenario.json", ScenarioArguments.OUT_ARGUMENT,
                "C:/out"
            };
            commandLine.AddRange(tourSwitches);
            Assert.That(ScenarioArguments.TryParse(commandLine.ToArray(), out ScenarioArguments arguments), Is.True);
            return arguments;
        }
    }
}
