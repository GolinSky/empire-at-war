using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace EmpireAtWar.Tests.Editor
{
    // DependencyExceptions.txt: one known violation per line, `From.Type -> To.Type  # rules; note`.
    // `standing` in the comment marks an approved exception that never shrinks. Lines must be well formed, unique and
    // name existing types; the fixture fails on any listed line that no longer matches a violation (stale).
    internal sealed class DependencyExceptionList
    {
        private static readonly Regex LINE = new Regex(@"^(\S+) -> (\S+)$");

        private DependencyExceptionList(Dictionary<string, string> lines, HashSet<string> standing, List<string> errors)
        {
            Lines = lines;
            Standing = standing;
            Errors = errors;
        }

        // Edge key -> the full line as written (comment included).
        public IReadOnlyDictionary<string, string> Lines { get; }
        public IReadOnlyCollection<string> Standing { get; }
        public IReadOnlyList<string> Errors { get; }

        public static DependencyExceptionList Load(string path, ModuleMap map)
        {
            Dictionary<string, string> lines = new Dictionary<string, string>(StringComparer.Ordinal);
            HashSet<string> standing = new HashSet<string>(StringComparer.Ordinal);
            List<string> errors = new List<string>();
            string[] text = File.ReadAllLines(path);
            for (int i = 0; i < text.Length; i++)
            {
                string raw = text[i].Trim();
                int hash = raw.IndexOf('#');
                string edge = (hash < 0 ? raw : raw.Substring(0, hash)).Trim();
                string comment = hash < 0 ? string.Empty : raw.Substring(hash + 1);
                if (edge.Length == 0)
                    continue;

                string location = $"{Path.GetFileName(path)}:{i + 1}";
                Match match = LINE.Match(edge);
                if (!match.Success)
                {
                    errors.Add($"{location}: malformed line '{raw}'");
                    continue;
                }
                string from = match.Groups[1].Value;
                string to = match.Groups[2].Value;
                if (!map.TryGet(from, out ProductionType source) || source.IsExternal)
                    errors.Add($"{location}: '{from}' is not a project type");
                if (!(map.TryGet(to, out ProductionType target) && !target.IsExternal) && DependencyRules.ThirdPartyModule(to) == null)
                    errors.Add($"{location}: '{to}' is not a project, Mirror, VContainer or UnityEngine type");
                if (lines.ContainsKey(edge))
                {
                    errors.Add($"{location}: duplicate line '{edge}'");
                    continue;
                }
                lines.Add(edge, raw);
                if (comment.Contains("standing"))
                    standing.Add(edge);
            }
            return new DependencyExceptionList(lines, standing, errors);
        }
    }
}
