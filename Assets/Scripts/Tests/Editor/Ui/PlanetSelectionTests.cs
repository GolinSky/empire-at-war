using System.Linq;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Ui.Base.Popups;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class PlanetSelectionTests
    {
        private const string SETUP_SCREEN_PATH = "Assets/Prefabs/Ui/MainMenu/SkirmishUi.prefab";
        private const string POPUP_PATH = "Assets/Prefabs/Ui/Popups/PlanetSelectionPopupUi.prefab";

        [Test]
        public void Gallery_ShowsEveryPlanetOnceWithBothPictures()
        {
            PlanetGallery gallery = LoadGallery<SkirmishUi>(SETUP_SCREEN_PATH);
            Assert.That(LoadGallery<PlanetSelectionPopupUi>(POPUP_PATH), Is.SameAs(gallery));
            Assert.That(gallery.Entries.Select(entry => entry.Planet),
                Is.EquivalentTo(PlanetTestAssets.LoadCatalog().Planets));
            foreach (PlanetGalleryEntry entry in gallery.Entries)
            {
                Assert.That(entry.Picture, Is.Not.Null, $"{entry.Planet.Key} has no planet picture.");
                Assert.That(entry.MapPattern, Is.Not.Null, $"{entry.Planet.Key} has no map picture.");
                Assert.That(gallery.Get(entry.Planet.PlanetType), Is.SameAs(entry));
            }
        }

        [Test]
        public void EverySelectablePlanet_UsesTheSameBattleMap()
        {
            var model = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load());
            var mapType = model.CreateBattle().Map.Type;
            foreach (PlanetType type in PlanetTestAssets.AllTypes())
            {
                model.SelectPlanet(type);
                Assert.That(model.CreateBattle().Map.Planet, Is.EqualTo(type));
                Assert.That(model.CreateBattle().Map.Type, Is.EqualTo(mapType));
            }
        }

        private static PlanetGallery LoadGallery<TScreen>(string path) where TScreen : MonoBehaviour
        {
            using var screen = new SerializedObject(
                AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<TScreen>());
            return (PlanetGallery)screen.FindProperty("gallery").objectReferenceValue;
        }
    }
}
