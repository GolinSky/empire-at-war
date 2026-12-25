using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Runs the content rules from the menu or with <c>unity command rts_core_validate_content</c>.</summary>
    public static class ContentValidationCommand
    {
        [MenuItem("RTS Core/Validate Content")]
        public static void ValidateFromMenu()
        {
            IReadOnlyList<ContentFinding> findings = ContentValidator.Validate(ContentAssets.Load());
            string report = CreateReport(findings);
            if (Has(findings, FindingSeverity.Error))
            {
                Debug.LogError(report);
            }
            else if (Has(findings, FindingSeverity.Warning))
            {
                Debug.LogWarning(report);
            }
            else
            {
                Debug.Log(report);
            }
        }

        [CliCommand("rts_core_validate_content", "Checks that the game's units, weapons, factions, planets and settings are wired. Changes nothing; fails when there is an error.")]
        public static ExitCode ValidateFromCli(CommandContext cmd)
        {
            IReadOnlyList<ContentFinding> findings = ContentValidator.Validate(ContentAssets.Load());
            object[] errors = ToRows(findings, FindingSeverity.Error);
            cmd.Result.Write(new { errors, warnings = ToRows(findings, FindingSeverity.Warning) });
            if (errors.Length == 0)
            {
                return ExitCode.Success;
            }

            cmd.Log.Error($"Content validation found {errors.Length} errors.");
            return ExitCode.Failed;
        }

        private static object[] ToRows(IEnumerable<ContentFinding> findings, FindingSeverity severity) =>
            findings.Where(finding => finding.Severity == severity)
                .Select(finding => (object)new { rule = finding.RuleId, asset = finding.AssetPath, message = finding.Message })
                .ToArray();

        private static bool Has(IEnumerable<ContentFinding> findings, FindingSeverity severity) =>
            findings.Any(finding => finding.Severity == severity);

        private static string CreateReport(IReadOnlyList<ContentFinding> findings)
        {
            StringBuilder report = new StringBuilder("Content validation: ")
                .Append(findings.Count(finding => finding.Severity == FindingSeverity.Error)).Append(" errors, ")
                .Append(findings.Count(finding => finding.Severity == FindingSeverity.Warning)).AppendLine(" warnings");
            foreach (IGrouping<string, ContentFinding> rule in findings.OrderBy(finding => finding.Severity)
                         .GroupBy(finding => finding.RuleId))
            {
                report.AppendLine().Append(rule.First().Severity).Append(' ').Append(rule.Key)
                    .Append(" (").Append(rule.Count()).AppendLine(")");
                foreach (ContentFinding finding in rule)
                {
                    report.Append("  ").Append(finding.Message).Append("  [").Append(finding.AssetPath).AppendLine("]");
                }
            }

            return report.ToString();
        }
    }
}
