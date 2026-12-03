using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Mono.Cecil;
using NUnit.Framework;
using UnityEngine;
using MvcModel = EmpireAtWar.Core.Model;

namespace EmpireAtWar.Tests.Editor
{
    // Module direction test (refactor wave W0-a). Reads the compiled Assembly-CSharp with Mono.Cecil, method bodies
    // included, maps every type to its target module (DependencyModules.txt) and checks rules R1–R7
    // (DependencyRules). Known violations live in DependencyExceptions.txt; the test fails on a new violation and on
    // a stale exception line. The list only shrinks: a wave removes its lines in the commit that fixes the code.
    // Every run writes Logs/DependencyCheck/summary.txt and DependencyExceptions.proposed.txt (the list as it would
    // be today, existing comments kept) so a rename wave can rewrite lines mechanically.
    [Category("Core")]
    public sealed class DependencyDirectionTests
    {
        private const string DATA_FOLDER = "Assets/Scripts/Tests/Editor/Core";
        private const string MODULES_FILE = "DependencyModules.txt";
        private const string EXCEPTIONS_FILE = "DependencyExceptions.txt";
        private const string REPORT_FOLDER = "Logs/DependencyCheck";

        private ModuleMap _map;
        private List<DependencyViolation> _violations;
        private DependencyExceptionList _exceptions;
        private string _projectRoot;
        private long _elapsedMs;

        [OneTimeSetUp]
        public void Analyze()
        {
            Stopwatch watch = Stopwatch.StartNew();
            _projectRoot = Path.GetDirectoryName(Application.dataPath);
            string dataFolder = Path.Combine(_projectRoot, DATA_FOLDER);
            SourceTypeIndex sources = SourceTypeIndex.Build(Application.dataPath);
            _map = ModuleMap.Build(Path.Combine(dataFolder, MODULES_FILE), typeof(MvcModel).Assembly, sources);
            Dictionary<string, HashSet<string>> edges = IlEdgeReader.Read(typeof(MvcModel).Assembly.Location);
            _violations = DependencyRules.Check(edges, _map);
            _exceptions = DependencyExceptionList.Load(Path.Combine(dataFolder, EXCEPTIONS_FILE), _map);
            _elapsedMs = watch.ElapsedMilliseconds;
            WriteReport(Path.Combine(dataFolder, EXCEPTIONS_FILE));
        }

        [Test]
        public void EveryProductionType_HasAModule()
        {
            Assert.That(_map.Errors, Is.Empty,
                $"{MODULES_FILE} does not map every Assembly-CSharp type, or names a missing folder or type.");
        }

        [Test]
        public void ProductionTypes_RespectModuleDirection()
        {
            Assert.That(_exceptions.Errors, Is.Empty, $"{EXCEPTIONS_FILE} has bad lines.");

            HashSet<string> found = new HashSet<string>(_violations.Select(violation => violation.Key), StringComparer.Ordinal);
            List<DependencyViolation> added = _violations.Where(violation => !_exceptions.Lines.ContainsKey(violation.Key)).ToList();
            List<string> stale = _exceptions.Lines.Keys.Where(key => !found.Contains(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();
            if (added.Count == 0 && stale.Count == 0)
                return;

            StringBuilder message = new StringBuilder();
            if (added.Count > 0)
            {
                message.AppendLine($"{added.Count} new violation(s). Fix the reference; the exception list only shrinks " +
                                   "(a wave that needs a new line stops and asks):");
                foreach (DependencyViolation violation in added)
                    message.AppendLine("  " + violation.ToExceptionLine());
            }
            if (stale.Count > 0)
            {
                message.AppendLine($"{stale.Count} stale exception line(s): the violation is gone, delete the line" +
                                   " (or rewrite it if the type was renamed):");
                foreach (string key in stale)
                    message.AppendLine("  " + key + RenameHint(key, added));
            }
            message.AppendLine($"Proposed list: {REPORT_FOLDER}/DependencyExceptions.proposed.txt");
            Assert.Fail(message.ToString());
        }

        [Test]
        public void EdgeReader_FollowsGenericMethodArguments()
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(typeof(GenericArgumentProbe).Assembly.Location,
                       new ReaderParameters { InMemory = true }))
            {
                TypeDefinition probe = assembly.MainModule.GetType(typeof(DependencyDirectionTests).FullName)
                    .NestedTypes.Single(nested => nested.Name == nameof(GenericArgumentProbe));
                HashSet<string> targets = new HashSet<string>();
                new TypeReferenceCollector(targets).AddTypeDefinition(probe);
                Assert.That(targets, Does.Contain(typeof(System.Text.RegularExpressions.Capture).FullName),
                    "A type used only as a generic method argument (CreateUi<ProductionUi>()) must be an edge.");
            }
        }

        [Test]
        public void SourceScanner_IndexesEveryTopLevelTypeInAFile()
        {
            const string SOURCE = @"
namespace A.B
{
    public class One { private string _s = ""}""; private char _c = '{'; class Nested { } string F(int x) => $""{x}}}""; }
    internal interface ITwo<T, U> where T : class { }
    public delegate void Three<T>(T value);
    enum Four { X }
}";
            Assert.That(SourceTypeScanner.ScanTopLevelTypes(SOURCE),
                Is.EqualTo(new[] { "A.B.One", "A.B.ITwo`2", "A.B.Three`1", "A.B.Four" }));
            Assert.That(SourceTypeScanner.ScanTopLevelTypes("namespace C.D;\npublic struct Five { }\npublic record Six(int A);"),
                Is.EqualTo(new[] { "C.D.Five", "C.D.Six" }));
        }

        // Names Capture only through a generic method argument.
        private sealed class GenericArgumentProbe
        {
            private static void Probe<T>()
            {
            }

            public static void Call()
            {
                Probe<System.Text.RegularExpressions.Capture>();
            }
        }

        // A stale A -> B next to a new A' -> B or A -> B' is most likely a rename.
        private static string RenameHint(string staleKey, List<DependencyViolation> added)
        {
            string[] parts = staleKey.Split(new[] { " -> " }, StringSplitOptions.None);
            DependencyViolation candidate = added.FirstOrDefault(violation => violation.From == parts[0] || violation.To == parts[1]);
            return candidate == null ? string.Empty : $"   (renamed? new: {candidate.Key})";
        }

        private void WriteReport(string exceptionsPath)
        {
            string reportFolder = Path.Combine(_projectRoot, REPORT_FOLDER);
            Directory.CreateDirectory(reportFolder);

            List<string> proposed = File.ReadAllLines(exceptionsPath).TakeWhile(line => line.StartsWith("#")).ToList();
            proposed.AddRange(_violations.Select(violation =>
                _exceptions.Lines.TryGetValue(violation.Key, out string existing) ? existing : violation.ToExceptionLine()));
            File.WriteAllLines(Path.Combine(reportFolder, "DependencyExceptions.proposed.txt"), proposed);

            StringBuilder summary = new StringBuilder();
            summary.AppendLine($"analysis_ms: {_elapsedMs}");
            summary.AppendLine($"types: {_map.Types.Count(type => !type.IsExternal)} project, {_map.Types.Count(type => type.IsExternal)} third-party");
            summary.AppendLine($"violations: {_violations.Count} edges ({_exceptions.Lines.Count} listed, {_exceptions.Standing.Count} standing)");
            foreach (string rule in DependencyRules.ALL_RULES)
            {
                List<DependencyViolation> byRule = _violations.Where(violation => violation.Rules.Contains(rule)).ToList();
                int standing = byRule.Count(violation => _exceptions.Standing.Contains(violation.Key));
                int fromTypes = byRule.Select(violation => violation.From).Distinct().Count();
                summary.AppendLine($"{rule}: {byRule.Count} edges from {fromTypes} types ({standing} standing)");
            }
            summary.AppendLine("modules:");
            foreach (IGrouping<string, ProductionType> module in _map.Types.GroupBy(type => type.Module).OrderBy(group => group.Key, StringComparer.Ordinal))
                summary.AppendLine($"  {module.Key}: {module.Count()}");
            summary.AppendLine($"ui base-type overrides ({_map.UiBaseTypeOverrides.Count}):");
            foreach (string line in _map.UiBaseTypeOverrides)
                summary.AppendLine("  " + line);
            summary.AppendLine($"map errors ({_map.Errors.Count}):");
            foreach (string line in _map.Errors)
                summary.AppendLine("  " + line);
            File.WriteAllText(Path.Combine(reportFolder, "summary.txt"), summary.ToString());
        }
    }
}
