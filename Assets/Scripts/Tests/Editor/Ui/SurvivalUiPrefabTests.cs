using System.Linq;
using SurvivalModel = EmpireAtWar.Ui.Menu.Survival.SurvivalModel;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Ui.Menu.Survival;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class SurvivalUiPrefabTests
    {
        [Test]
        public void Setup_BindsChoicesAndToggleAndEnablesGameplay()
        {
            GameObject root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Ui/MainMenu/SurvivalUi.prefab");
            try
            {
                SurvivalUi view = root.GetComponent<SurvivalUi>();
                SurvivalModel model = new SurvivalModel(TestGameDefaults.Load());
                FactionCatalog factions = TestFactionCatalog.Load();
                SurvivalRouteUiController presenter = new SurvivalRouteUiController(null, null, model, null, null, null, factions, null, null);
                view.SetModel(model);
                view.AssignPresenter(presenter);
                view.SetFactions(factions);
                view.Initialize();
                SerializedObject fields = new SerializedObject(view);
                foreach (string field in new[] { "closeButton", "startButton", "playerFaction", "allyFaction",
                             "enemyFaction", "mapSize", "difficulty", "superWeapons" })
                    Assert.That(fields.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
                Assert.That(((Button)fields.FindProperty("startButton").objectReferenceValue).interactable, Is.True);
                TMP_Dropdown enemies = (TMP_Dropdown)fields.FindProperty("enemyFaction").objectReferenceValue;
                Assert.That(enemies.options.Select(option => option.text), Is.EqualTo(factions.GetDisplayNames()));
                Assert.That(enemies.value, Is.EqualTo(factions.IndexOf(model.EnemyFaction)));
                TMP_Dropdown allies = (TMP_Dropdown)fields.FindProperty("allyFaction").objectReferenceValue;
                Assert.That(allies.options.Count, Is.EqualTo(factions.Factions.Count + 1));
                allies.value = 1;
                Assert.That(model.AllyFaction, Is.EqualTo(factions.At(0).FactionType));
                Toggle toggle = (Toggle)fields.FindProperty("superWeapons").objectReferenceValue;
                toggle.isOn = false;
                Assert.That(model.CreateBattle().HasFeature(BattleFeatures.SuperWeapons), Is.False);
                view.Dispose();
                toggle.isOn = true;
                Assert.That(model.SuperWeapons, Is.False, "Disposal removes the input listener.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
