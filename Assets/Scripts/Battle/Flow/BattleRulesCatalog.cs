using EmpireAtWar.Core;
using UnityEngine;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>The rules of every ruleset; a battle picks one by <see cref="BattleDefinition.Ruleset"/>.</summary>
    [CreateAssetMenu(fileName = nameof(BattleRulesCatalog), menuName = "Data/BattleRulesCatalog")]
    public class BattleRulesCatalog : Data
    {
        [SerializeField] private DictionaryWrapper<BattleRuleset, BattleRules> entries;

        public BattleRules Get(BattleRuleset ruleset) => entries.Dictionary[ruleset];
    }
}
