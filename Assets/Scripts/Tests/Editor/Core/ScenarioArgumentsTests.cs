using System;
using EmpireAtWar.Composition;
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
    }
}
