using EmpireAtWar.Composition;
using EmpireAtWar.Platform.Saves;
using UnityEditor;
using UnityEngine;
using VContainer;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The save migration steps the shipped project registers.</summary>
    public static class TestSaveMigrations
    {
        private const string PROJECT_PREFAB_PATH = "Assets/Resources/ProjectContext.prefab";

        public static SaveMigrationSteps Load()
        {
            var project = AssetDatabase.LoadAssetAtPath<GameObject>(PROJECT_PREFAB_PATH);
            var builder = new ContainerBuilder();
            project.GetComponent<ProjectScope>().GameInstaller.InstallProject(builder);
            builder.Register<SaveMigrationSteps>(Lifetime.Singleton);
            using IObjectResolver container = builder.Build();
            return container.Resolve<SaveMigrationSteps>();
        }
    }
}
