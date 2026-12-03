using System;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Economy
{
    [Serializable]
    public class FactionResearchWrapper : DictionaryWrapper<ResearchType, ResearchLineData> {}
}
