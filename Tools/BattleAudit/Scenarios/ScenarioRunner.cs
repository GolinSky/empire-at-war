using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EmpireAtWar.Composition;
using EmpireAtWar.Game.DevBattles;
using VContainer;
using Object = UnityEngine.Object;

// Editor entries for scripted battle scenarios (avoidance telemetry). Not part of the game: lives outside Assets/ and
// runs through `unity command script run --file Tools/BattleAudit/Scenarios/ScenarioRunner.cs --entry ScenarioRunner.<Entry>`.
// Every entry is one short call; run_battle.sh chains them. State between calls lives in <outDir>/manifest.json.
// The work is in Assets/Game/DevBattles, shared with development players (run_player.sh).
public static class ScenarioRunner
{
    /// <summary>"menu" once MainMenuScope is up, "battle Running|..." inside a battle, else "loading".</summary>
    public static string Ready()
    {
        if (Object.FindAnyObjectByType<BattleScope>() != null) return "battle " + Clock();
        return Object.FindAnyObjectByType<MainMenuScope>() != null ? "menu" : "loading";
    }

    public static string Clock() =>
        Object.FindAnyObjectByType<BattleScope>() == null ? "noBattle" : Steps().Clock();

    /// <summary>Sets up the skirmish lobby from the file's "battle" block and starts the battle on its fixed map seed.</summary>
    public static string StartBattle(string scenarioFile) =>
        Object.FindAnyObjectByType<MainMenuScope>().Container.Resolve<ScenarioBattleLauncher>()
            .StartBattle(ScenarioFile.Read(scenarioFile));

    /// <summary>Fast speed, freezes the enemy AI and spawns the groups; creates the manifest.</summary>
    public static string Prepare(string scenarioFile, string outDir)
    {
        var manifest = new ScenarioManifest { scenarioFile = Path.GetFullPath(scenarioFile) };
        string line = Steps().Prepare(ScenarioFile.Read(scenarioFile), manifest);
        manifest.Save(outDir);
        return line;
    }

    /// <summary>Gives each group member its entity id and records the telemetry stem and map seed.</summary>
    public static string AssignGroups(string scenarioFile, string outDir)
    {
        ScenarioManifest manifest = ScenarioManifest.Load(outDir);
        manifest.ReadTelemetry();
        string line = Steps().AssignGroups(ScenarioFile.Read(scenarioFile), manifest);
        manifest.Save(outDir);
        return "stem=" + manifest.telemetryStem + " seed=" + manifest.mapSeed + " " + line;
    }

    /// <summary>Brings the step's line-up ships to their fixed slots. Does nothing for a step without a line-up.</summary>
    public static async Task<string> Lineup(string scenarioFile, string outDir, int stepIndex)
    {
        ScenarioManifest manifest = ScenarioManifest.Load(outDir);
        string line = await Steps().LineupAsync(ScenarioFile.Read(scenarioFile), manifest, stepIndex, CancellationToken.None);
        manifest.Save(outDir);
        return line;
    }

    /// <summary>Gives the step's orders and waits until the ordered ships settle.</summary>
    public static async Task<string> Scenario(string scenarioFile, string outDir, int stepIndex)
    {
        ScenarioManifest manifest = ScenarioManifest.Load(outDir);
        string line = await Steps().OrdersAsync(ScenarioFile.Read(scenarioFile), manifest, stepIndex, CancellationToken.None);
        manifest.Save(outDir);
        return line;
    }

    /// <summary>Records the end time and telemetry stem; the driver leaves Play Mode afterwards.</summary>
    public static string Finish(string outDir)
    {
        ScenarioManifest manifest = ScenarioManifest.Load(outDir);
        string line = Steps().Finish(manifest);
        manifest.Save(outDir);
        return line;
    }

    private static ScenarioBattleSteps Steps() =>
        Object.FindAnyObjectByType<BattleScope>().Container.Resolve<ScenarioBattleSteps>();
}
