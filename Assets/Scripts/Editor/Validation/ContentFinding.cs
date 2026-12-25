using UnityEditor;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>One content problem: the rule that found it, the asset to open and what is wrong.</summary>
    public sealed class ContentFinding
    {
        public string RuleId { get; }
        public FindingSeverity Severity { get; }
        public string AssetPath { get; }
        public string Message { get; }

        private ContentFinding(string ruleId, FindingSeverity severity, Object asset, string message)
        {
            RuleId = ruleId;
            Severity = severity;
            AssetPath = AssetDatabase.GetAssetPath(asset);
            Message = message;
        }

        public static ContentFinding Error(string ruleId, Object asset, string message) =>
            new ContentFinding(ruleId, FindingSeverity.Error, asset, message);

        public static ContentFinding Warning(string ruleId, Object asset, string message) =>
            new ContentFinding(ruleId, FindingSeverity.Warning, asset, message);

        public override string ToString() => $"{Severity} {RuleId}: {AssetPath}: {Message}";
    }
}
