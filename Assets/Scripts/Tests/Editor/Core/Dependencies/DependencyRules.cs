using System;
using System.Collections.Generic;

namespace EmpireAtWar.Tests.Editor
{
    // The module direction rules (vault: 22_Tests_Editor - Dependency Test Spec). Layer = first segment of the module.
    //   R1 Core names no other project module.
    //   R2 Only Composition and Game name a Composition type.
    //   R3 Battle/* (except Battle/EnemyAi) names no Ui/*, Platform/Networking, Platform/Saves, Battle/EnemyAi, Tutorial type.
    //   R4 Platform/* names no Ui/* type.
    //   R5 Mirror only in Platform/Networking.
    //   R6 A non-MonoBehaviour type outside Composition and Game names no VContainer type; installers (IInstaller) exempt.
    //   R7 Types deriving Model name no UnityEngine type.
    //   R8 Only Game (Assets/Game, this game's own code) names a Game type; Game may name every module.
    //      Constants are inlined by the compiler, so a package file that only names KnownShips.X is not seen here.
    // Third-party code compiled into Assembly-CSharp (module External) is neither checked nor a forbidden target.
    internal static class DependencyRules
    {
        public static readonly string[] ALL_RULES = { "R1", "R2", "R3", "R4", "R5", "R6", "R7", "R8" };

        private const string CORE = "Core";
        private const string COMPOSITION = "Composition";
        private const string BATTLE = "Battle";
        private const string UI = "Ui";
        private const string PLATFORM = "Platform";
        private const string TUTORIAL = "Tutorial";
        private const string GAME = "Game";
        private const string ENEMY_AI = "Battle/EnemyAi";
        private const string NETWORKING = "Platform/Networking";
        private const string SAVES = "Platform/Saves";

        public static List<DependencyViolation> Check(Dictionary<string, HashSet<string>> edges, ModuleMap map)
        {
            List<DependencyViolation> violations = new List<DependencyViolation>();
            foreach (KeyValuePair<string, HashSet<string>> edge in edges)
            {
                if (!map.TryGet(edge.Key, out ProductionType source) || source.IsExternal)
                    continue;
                foreach (string to in edge.Value)
                {
                    List<string> rules = new List<string>();
                    string toModule;
                    if (map.TryGet(to, out ProductionType target))
                    {
                        if (target.IsExternal)
                            continue;
                        toModule = target.Module;
                        CheckProjectEdge(source, target, rules);
                    }
                    else
                    {
                        toModule = ThirdPartyModule(to);
                        if (toModule == null)
                            continue;
                        CheckThirdPartyEdge(source, toModule, rules);
                    }
                    if (rules.Count > 0)
                        violations.Add(new DependencyViolation(source.FullName, to, source.Module, toModule, rules));
                }
            }
            violations.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return violations;
        }

        private static void CheckProjectEdge(ProductionType source, ProductionType target, List<string> rules)
        {
            if (source.Layer == CORE && target.Layer != CORE)
                rules.Add("R1");
            if (target.Layer == COMPOSITION && source.Layer != COMPOSITION && source.Layer != GAME)
                rules.Add("R2");
            if (source.Layer == BATTLE && source.Module != ENEMY_AI &&
                (target.Layer == UI || target.Module == NETWORKING || target.Module == SAVES || target.Module == ENEMY_AI || target.Layer == TUTORIAL))
                rules.Add("R3");
            if (source.Layer == PLATFORM && target.Layer == UI)
                rules.Add("R4");
            if (target.Layer == GAME && source.Layer != GAME)
                rules.Add("R8");
        }

        private static void CheckThirdPartyEdge(ProductionType source, string toModule, List<string> rules)
        {
            if (toModule == "Mirror" && source.Module != NETWORKING)
                rules.Add("R5");
            if (toModule == "VContainer" && source.Layer != COMPOSITION && source.Layer != GAME &&
                !source.IsMonoBehaviour && !source.IsInstaller)
                rules.Add("R6");
            if (toModule == "UnityEngine" && source.IsModel)
                rules.Add("R7");
        }

        // The libraries the rules talk about, by namespace root; null for any other library.
        public static string ThirdPartyModule(string fullName)
        {
            foreach (string root in new[] { "Mirror", "VContainer", "UnityEngine" })
                if (fullName.StartsWith(root + ".", StringComparison.Ordinal))
                    return root;
            return null;
        }
    }
}
