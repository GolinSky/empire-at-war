using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

// Global namespace: an NUnit SetUpFixture only wraps tests in its own namespace, and the editor tests span several.
// The only one there: NUnit runs just one SetUpFixture of the global namespace and skips the others silently.
[SetUpFixture]
public sealed class EditModeTestSetUp
{
    private HashSet<GameObject> _rootsBefore;

    // The game fills these key tables at project start, which Edit Mode tests skip.
    [OneTimeSetUp]
    public void RegisterKeys()
    {
        UnitCatalog units = EditorUnitCatalog.Load();
        foreach (UnitDefinition ship in units.Ships)
        {
            UnitKeys.Register(ship.TypeId, ship.Key);
        }

        foreach (UnitDefinition squadron in units.Squadrons)
        {
            UnitKeys.Register(squadron.TypeId, squadron.Key);
        }

        foreach (FactionDefinition faction in TestFactionCatalog.Load().Factions)
        {
            FactionLogKeys.Register(faction.Id, faction.Key);
            ResearchKeys.Register(faction);
        }

        PlanetKeys.Register(PlanetTestAssets.LoadCatalog());
        CombatLogKeys.Register(EditorWeaponCatalog.LoadWeapons(), EditorWeaponCatalog.LoadDamageMatrix());
        StructureKeys.Register(EditorStructureCatalog.LoadPlatforms(), EditorStructureCatalog.LoadFacilities());
        SuperWeaponKeys.Register(EditorSuperWeaponCatalog.Load());
        ShipAbilityKeys.Register(EditorAbilityCatalog.Load());
    }

    [OneTimeSetUp]
    public void RecordRoots() => _rootsBefore = new HashSet<GameObject>(CollectSavedRoots());

    // Edit Mode tests build real scopes in the open scene; an unparented object a service forgets to destroy
    // there is written to disk on the next scene save (how MusicSource(Clone) ended up in MainMenuScene).
    [OneTimeTearDown]
    public void AssertNoLeakedRoots()
    {
        string[] leaked = CollectSavedRoots()
            .Where(root => !_rootsBefore.Contains(root))
            .Select(root => $"{root.scene.path}: {root.name}")
            .ToArray();
        Assert.That(leaked, Is.Empty, "Edit Mode tests left objects in loaded scenes.");
    }

    private static IEnumerable<GameObject> CollectSavedRoots()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (GameObject root in scene.GetRootGameObjects())
                if ((root.hideFlags & HideFlags.DontSaveInEditor) == 0) yield return root;
        }
    }
}
