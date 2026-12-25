using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Every ability entry under its stable number, which saves, network messages, unit data and ability sounds carry.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(ShipAbilityCatalog), menuName = "Data/ShipAbilityCatalog")]
    public sealed class ShipAbilityCatalog : Data
    {
        [SerializeField] private DictionaryWrapper<ShipAbilityId, ShipAbilityDefinition> definitions;
        [SerializeField] private AutoPowerTuning autoPower = new AutoPowerTuning();

        public AutoPowerTuning AutoPower => autoPower;

        /// <summary>The rows in asset order.</summary>
        public IEnumerable<(ShipAbilityId Id, ShipAbilityDefinition Definition)> Abilities =>
            definitions.KeyValueList.Select(row => (row.Key, row.Value));

        public ShipAbilityDefinition Get(ShipAbilityId id) => definitions.Dictionary[id];

        /// <summary>Every unit part these abilities ask for.</summary>
        public AbilityUnitParts GetUnitParts(IReadOnlyList<ShipAbilityId> abilities)
        {
            AbilityUnitParts parts = AbilityUnitParts.None;
            for (int i = 0; i < abilities.Count; i++)
            {
                parts |= Get(abilities[i]).Settings.UnitParts;
            }

            return parts;
        }
    }
}
