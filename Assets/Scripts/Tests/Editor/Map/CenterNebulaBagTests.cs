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

        [TestCase(1)]
        [TestCase(77)]
        [TestCase(-5)]
        public void EveryFullBag_HoldsExactlyItsCenterCards(int seed)
        {
            CenterNebulaBag bag = new CenterNebulaBag();
            Random random = new Random(seed);
            for (int round = 0; round < 25; round++)
            {
                int centers = Enumerable.Range(0, CenterNebulaBag.BAG_SIZE).Count(_ => bag.Draw(random));
                Assert.That(centers, Is.EqualTo(CenterNebulaBag.CENTER_CARDS), $"seed {seed}, bag {round}");
            }
        }

        [Test]
        public void HalfDrawnBag_SurvivesAJsonRoundTrip()
        {
            CenterNebulaBag bag = new CenterNebulaBag();
            Random random = new Random(3);
            int centers = 0;
            for (int i = 0; i < CenterNebulaBag.BAG_SIZE / 2; i++)
                if (bag.Draw(random)) centers++;

            CenterNebulaBag restored = JsonUtility.FromJson<CenterNebulaBag>(JsonUtility.ToJson(bag));
            for (int i = CenterNebulaBag.BAG_SIZE / 2; i < CenterNebulaBag.BAG_SIZE; i++)
                if (restored.Draw(random)) centers++;

            Assert.That(centers, Is.EqualTo(CenterNebulaBag.CENTER_CARDS),
                "A restarted game continues the same bag instead of starting a fresh one");
        }

        [Test]
        public void Picker_DrawsOnlyForFlaggedPlanets()
        {
            MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            PlanetType[] planets = (PlanetType[])Enum.GetValues(typeof(PlanetType));
            PlanetType flagged = planets.First(planet => settings.Profiles.Get(planet).NebulaOnMainRelay);
            PlanetType plain = planets.First(planet => !settings.Profiles.Get(planet).NebulaOnMainRelay);
            FakeBagStore store = new FakeBagStore();
            CenterNebulaPicker picker = new CenterNebulaPicker(settings, store);

            for (int i = 0; i < CenterNebulaBag.BAG_SIZE; i++)
                Assert.That(picker.Draw(plain), Is.False, $"{plain} has no center nebula");
            Assert.That(store.Saves, Is.Zero, "Unflagged planets leave the bag untouched");

            int centers = Enumerable.Range(0, CenterNebulaBag.BAG_SIZE * 3).Count(_ => picker.Draw(flagged));
            Assert.That(centers, Is.EqualTo(CenterNebulaBag.CENTER_CARDS * 3));
            Assert.That(store.Saves, Is.EqualTo(CenterNebulaBag.BAG_SIZE * 3));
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
