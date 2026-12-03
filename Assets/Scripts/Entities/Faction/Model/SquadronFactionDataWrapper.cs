using System;
using EmpireAtWar.Battle.Entities;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Models.Factions
{
    [Serializable]
    public class SquadronFactionDataWrapper : DictionaryWrapper<SquadronType, FactionData> {}
}
