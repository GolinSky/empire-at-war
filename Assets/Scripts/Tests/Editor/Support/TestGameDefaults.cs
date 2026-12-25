using EmpireAtWar.Battle.Flow;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The shipped game defaults, for setup screens and battles built from them.</summary>
    public static class TestGameDefaults
    {
        private const string DEFAULTS_PATH = "Assets/Settings/Data/Battles/GameDefaultsData.asset";

        public static GameDefaultsData Load() => AssetDatabase.LoadAssetAtPath<GameDefaultsData>(DEFAULTS_PATH);
    }
}
