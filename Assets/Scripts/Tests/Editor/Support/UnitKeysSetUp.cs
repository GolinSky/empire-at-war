using EmpireAtWar.Battle.Entities;
using NUnit.Framework;
using UnityEditor;

// Global namespace, as SceneLeakGuard: the game fills the unit keys at project start, which Edit Mode tests skip.
[SetUpFixture]
public sealed class UnitKeysSetUp
{
    private const string CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";

    [OneTimeSetUp]
    public void RegisterKeys()
    {
        UnitCatalog catalog = AssetDatabase.LoadAssetAtPath<UnitCatalog>(CATALOG_PATH);
        foreach (UnitDefinition ship in catalog.Ships)
        {
            UnitKeys.Register(ship.TypeId, ship.Key);
        }

        foreach (UnitDefinition squadron in catalog.Squadrons)
        {
            UnitKeys.Register(squadron.TypeId, squadron.Key);
        }
    }
}
