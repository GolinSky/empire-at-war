using System;
using EmpireAtWar.Battle.Entities;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Economy
{
    [Serializable]
    public class SquadronFactionDataWrapper : DictionaryWrapper<SquadronType, FactionData> {}
}
