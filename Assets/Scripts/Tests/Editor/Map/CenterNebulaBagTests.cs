using System;
using System.Linq;
using EmpireAtWar.Battle.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Map")]
    public sealed class CenterNebulaBagTests
    {
        private const string SETTINGS_PATH = "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset";

        [TestCase(1, true)]
        [TestCase(77, true)]
        [TestCase(-5, false)]
        [TestCase(12, false)]
        public void EveryFullBag_HoldsExactlyItsCenterCards(int seed, bool flaggedPlanet)
        {
            int size = flaggedPlanet ? CenterNebulaBag.FLAGGED_BAG_SIZE : CenterNebulaBag.PLAIN_BAG_SIZE;
            int cards = flaggedPlanet ? CenterNebulaBag.FLAGGED_CENTER_CARDS : CenterNebulaBag.PLAIN_CENTER_CARDS;
            CenterNebulaBag bag = new CenterNebulaBag();
            Random random = new Random(seed);
            for (int round = 0; round < 25; round++)
            {
                int centers = Enumerable.Range(0, size).Count(_ => bag.Draw(random, flaggedPlanet));
                Assert.That(centers, Is.EqualTo(cards), $"seed {seed}, bag {round}");
            }
        }

        [Test]
        public void FlaggedPlanetsHoldTheCenterMoreOftenThanOthers()
        {
            float flagged = (float)CenterNebulaBag.FLAGGED_CENTER_CARDS / CenterNebulaBag.FLAGGED_BAG_SIZE;
            float plain = (float)CenterNebulaBag.PLAIN_CENTER_CARDS / CenterNebulaBag.PLAIN_BAG_SIZE;
            Assert.That(plain, Is.GreaterThan(0f), "Any planet may get a center hazard");
            Assert.That(plain, Is.LessThan(flagged));
            Assert.That(flagged, Is.LessThan(0.5f), "A center hazard stays the exception even on flagged planets");
        }

        [Test]
        public void HalfDrawnBag_SurvivesAJsonRoundTrip()
        {
            CenterNebulaBag bag = new CenterNebulaBag();
            Random random = new Random(3);
            int half = CenterNebulaBag.FLAGGED_BAG_SIZE / 2;
            int centers = 0;
            for (int i = 0; i < half; i++)
                if (bag.Draw(random, true)) centers++;

            CenterNebulaBag restored = JsonUtility.FromJson<CenterNebulaBag>(JsonUtility.ToJson(bag));
            for (int i = half; i < CenterNebulaBag.FLAGGED_BAG_SIZE; i++)
                if (restored.Draw(random, true)) centers++;

            Assert.That(centers, Is.EqualTo(CenterNebulaBag.FLAGGED_CENTER_CARDS),
                "A restarted game continues the same bag instead of starting a fresh one");
        }

        [Test]
        public void Picker_DrawsEachPlanetFromItsOwnBag()
        {
            MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            PlanetType[] planets = (PlanetType[])Enum.GetValues(typeof(PlanetType));
            PlanetType flagged = planets.First(planet => settings.Profiles.Get(planet).NebulaOnMainRelay);
            PlanetType plain = planets.First(planet => !settings.Profiles.Get(planet).NebulaOnMainRelay);
            FakeBagStore store = new FakeBagStore();
            CenterNebulaPicker picker = new CenterNebulaPicker(settings, store);

            int plainCenters = Enumerable.Range(0, CenterNebulaBag.PLAIN_BAG_SIZE * 2).Count(_ => picker.Draw(plain));
            int flaggedCenters = Enumerable.Range(0, CenterNebulaBag.FLAGGED_BAG_SIZE * 3)
                .Count(_ => picker.Draw(flagged));

            Assert.That(plainCenters, Is.EqualTo(CenterNebulaBag.PLAIN_CENTER_CARDS * 2));
            Assert.That(flaggedCenters, Is.EqualTo(CenterNebulaBag.FLAGGED_CENTER_CARDS * 3));
            Assert.That(store.Saves,
                Is.EqualTo(CenterNebulaBag.PLAIN_BAG_SIZE * 2 + CenterNebulaBag.FLAGGED_BAG_SIZE * 3));
        }

        private sealed class FakeBagStore : ICenterNebulaBagStore
        {
            private readonly CenterNebulaBag _bag = new CenterNebulaBag();
            public int Saves { get; private set; }

            public CenterNebulaBag Load() => _bag;

            public void Save(CenterNebulaBag bag) => Saves++;
        }
    }
}
