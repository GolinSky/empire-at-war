using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Economy")]
    public sealed class EconomyTuningTests
    {
        private const string SHARED_PATH = "Assets/Settings/Data/Factions/Shared/";

        [TestCase("Empire")]
        [TestCase("Republic")]
        [TestCase("Rebellion")]
        [TestCase("Separatist")]
        [TestCase("Underworld")]
        public void ResearchRoster_ContainsEveryResearchLine(string faction)
        {
            var research = new FactionResearchModel(CreateRoster(faction));
            Assert.That(research.ResearchTypes, Is.EquivalentTo(
                EditorResearchCatalog.LoadAll().Select(definition => definition.ResearchType)));
        }

        [TestCase("Empire")]
        [TestCase("Republic")]
        [TestCase("Rebellion")]
        [TestCase("Separatist")]
        [TestCase("Underworld")]
        public void StationResearch_ReplacesTierAndDoesNotChangeMiningResearch(string faction)
        {
            FactionRoster roster = CreateRoster(faction);
            ResearchTierData[] tiers = roster.ResearchLines[TestResearch.INCREASED_STATION_INCOME].Tiers;
            Assert.That(tiers, Has.Length.GreaterThanOrEqualTo(2));
            float mining1 = TierMultiplier(roster, TestResearch.INCREASED_PRODUCTION, 1, ResearchStat.Income);
            float mining2 = TierMultiplier(roster, TestResearch.INCREASED_PRODUCTION, 2, ResearchStat.Income);
            float station1 = TierMultiplier(roster, TestResearch.INCREASED_STATION_INCOME, 1, ResearchStat.StationIncome);
            float station2 = TierMultiplier(roster, TestResearch.INCREASED_STATION_INCOME, 2, ResearchStat.StationIncome);
            Assert.That(mining1, Is.GreaterThan(1f));
            Assert.That(mining2, Is.GreaterThan(mining1));
            Assert.That(station1, Is.GreaterThan(1f));
            Assert.That(station2, Is.GreaterThan(station1));

            FactionResearchModel research = new FactionResearchModel(roster);
            Assert.That(research.StationIncomeMultiplier, Is.EqualTo(1f));
            research.Complete(TestResearch.INCREASED_PRODUCTION);
            Assert.That(research.IncomeMultiplier, Is.EqualTo(mining1).Within(0.0001f));
            Assert.That(research.StationIncomeMultiplier, Is.EqualTo(1f));

            research.Complete(TestResearch.INCREASED_STATION_INCOME);
            Assert.That(research.StationIncomeMultiplier, Is.EqualTo(station1).Within(0.0001f));
            Assert.That(research.IncomeMultiplier, Is.EqualTo(mining1).Within(0.0001f));
            research.Complete(TestResearch.INCREASED_STATION_INCOME);
            Assert.That(research.StationIncomeMultiplier, Is.EqualTo(station2).Within(0.0001f), "A tier replaces the previous one.");
            Assert.That(research.IncomeMultiplier, Is.EqualTo(mining1).Within(0.0001f));
            research.Complete(TestResearch.INCREASED_PRODUCTION);
            Assert.That(research.IncomeMultiplier, Is.EqualTo(mining2).Within(0.0001f));
            Assert.That(research.StationIncomeMultiplier, Is.EqualTo(station2).Within(0.0001f));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void StationIncome_GrowsWithLevelAndResearchRefreshesRegisteredProviders(int level)
        {
            FactionRoster roster = CreateRoster("Empire");
            FactionResearchModel research = new FactionResearchModel(roster);
            ProductionModel faction = new ProductionModel(
                Load<StationLevelData>(SHARED_PATH + "StationLevelData.asset"), roster)
            { CurrentLevel = level };
            var owner = TestPlayers.CreateDuel().Get(TestPlayers.Human);
            EconomyData data = Load<EconomyData>("Assets/Settings/Data/Economy/EconomyData.asset");
            EconomyService economy = new EconomyService(new EconomyModel(data, 100f), data,
                new BattleStateNotifier(), new PlayerRegistry(), owner, research);
            ProductionService station = new ProductionService(null, null, null, economy, null,
                faction, research, null, owner, null, new SecondStationLevelModel(),
                TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()), null, null);
            economy.Initialize();
            try
            {
                economy.AddProvider(station.StationIncomeSource);
                float stationIncome = station.StationIncomeSource.Income;
                faction.CurrentLevel = 1;
                Assert.That(stationIncome, Is.EqualTo(level * station.StationIncomeSource.Income).Within(0.0001f),
                    "Station income grows in equal steps per level.");
                faction.CurrentLevel = level;
                float baseIncome = stationIncome + economy.Income;
                Assert.That(economy.TotalIncome, Is.EqualTo(baseIncome).Within(0.0001f));
                economy.AddProvider(new FixedIncomeProvider());
                research.Complete(TestResearch.INCREASED_STATION_INCOME);
                Assert.That(economy.TotalIncome, Is.EqualTo(baseIncome * research.StationIncomeMultiplier + 60f).Within(0.0001f));
                Assert.That(economy.IncomeBreakdown.StationResearchBonus,
                    Is.EqualTo(baseIncome * (research.StationIncomeMultiplier - 1f)).Within(0.0001f));
                research.Complete(TestResearch.INCREASED_STATION_INCOME);
                Assert.That(economy.TotalIncome, Is.EqualTo(baseIncome * research.StationIncomeMultiplier + 60f).Within(0.0001f));
                Assert.That(research.StationIncomeMultiplier, Is.GreaterThan(1f));
            }
            finally
            {
                economy.LateDispose();
            }
        }

        [TestCase(2, 8)]
        [TestCase(2, 12)]
        [TestCase(4, 10)]
        [TestCase(6, 16)]
        [TestCase(8, 22)]
        public void MiningPool_PaysTheSamePerPlayerForTheSameShareOfTheMap(int players, int spots)
        {
            // One of two equal teams holds half the spots and splits their income between its members.
            float perMember = MiningPool.GetSpotIncome(players, spots) * (spots / 2f) / (players / 2f);

            Assert.That(perMember, Is.EqualTo(MiningPool.PER_PLAYER).Within(0.0001f));
        }

        [TestCase(1, 6)]
        [TestCase(2, 8)]
        [TestCase(3, 12)]
        public void SurvivalPool_PaysEachDefenderTheSameForTheWholeRing(int defenders, int spots)
        {
            // The defenders hold the whole ring and split each spot's income between them.
            float perDefender = MiningPool.GetSurvivalSpotIncome(defenders, spots) * spots / defenders;
            float skirmishHalfMap = MiningPool.GetSpotIncome(2, 8) * 4f;

            Assert.That(perDefender, Is.EqualTo(MiningPool.GetSurvivalSpotIncome(1, 6) * 6f).Within(0.0001f));
            Assert.That(perDefender, Is.EqualTo(2f * skirmishHalfMap).Within(0.0001f),
                "The whole ring pays a defender what the whole skirmish map would.");
        }

        [Test]
        public void SecondStation_RaisesIncomeWhileItStands()
        {
            FactionRoster roster = CreateRoster("Empire");
            FactionResearchModel research = new FactionResearchModel(roster);
            ProductionModel faction = new ProductionModel(
                Load<StationLevelData>(SHARED_PATH + "StationLevelData.asset"), roster) { CurrentLevel = 3 };
            var secondStation = new SecondStationLevelModel();
            ProductionService station = new ProductionService(null, null, null, null, null,
                faction, research, null, TestPlayers.CreateDuel().Get(TestPlayers.Human), null, secondStation,
                TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()), null, null);

            float single = station.StationIncomeSource.Income;
            secondStation.IsBuilt = true;
            float withSecond = station.StationIncomeSource.Income;
            Assert.That(withSecond, Is.GreaterThan(single));
            Assert.That(withSecond, Is.LessThan(2f * single), "The second station adds less than a full station.");
            secondStation.CompleteLevelUpgrade();
            Assert.That(station.StationIncomeSource.Income, Is.EqualTo(withSecond));
            secondStation.HandleLost();
            Assert.That(station.StationIncomeSource.Income, Is.EqualTo(single));
        }

        [Test]
        public void IncomeDelay_SurvivesSaveSoLoadingDoesNotPayEarly()
        {
            EconomyData data = Load<EconomyData>("Assets/Settings/Data/Economy/EconomyData.asset");
            EconomyModel model = new EconomyModel(data, 100f);
            Assert.That(model.AdvanceIncomeTimer(0f, 10f), Is.True);
            Assert.That(model.AdvanceIncomeTimer(4f, 10f), Is.False);

            PlayerSave save = PlayerSave.Create(TestPlayers.Human);
            save.SetMoney(model.Money, model.IncomeTimeLeft);
            PlayerSave loadedSave = JsonUtility.FromJson<PlayerSave>(JsonUtility.ToJson(save));
            EconomyModel loaded = new EconomyModel(data, 100f);
            loaded.Restore(loadedSave.Money, loadedSave.IncomeTimeLeft);

            Assert.That(loaded.AdvanceIncomeTimer(0f, 10f), Is.False);
            Assert.That(loaded.AdvanceIncomeTimer(5f, 10f), Is.False);
            Assert.That(loaded.AdvanceIncomeTimer(1f, 10f), Is.True);
        }

        [TestCase(TestMiningFacilities.COMMON_MINER, "MiningFacility")]
        [TestCase(TestMiningFacilities.BATTLE_MINER, "MiningFacility")]
        [TestCase(TestMiningFacilities.ASTEROID_MINER, "AsteroidMiningFacility")]
        [TestCase(TestMiningFacilities.TIBANNA_GAS_STATION, "TibannaGasStation")]
        public void MiningFacilityCatalog_ResolvesCanonicalAddresses(MiningFacilityType type, string expected)
        {
            MiningFacilityDefinition facility = EditorStructureCatalog.LoadFacilities().GetDefinition(type);
            Assert.That(facility.DataAddress, Is.EqualTo(expected + "Data"));
            Assert.That(facility.ViewAddress, Is.EqualTo(expected + "View"));
        }

        [Test]
        public void MiningFacilityCatalog_RejectsUnknownTypes()
        {
            Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() =>
                EditorStructureCatalog.LoadFacilities().GetDefinition((MiningFacilityType)999));
        }

        [Test]
        public void SkirmishStartingCredits_DefaultLiesInsideAPositiveRange()
        {
            IStartingMoneyData data = Load<EconomyData>("Assets/Settings/Data/Economy/EconomyData.asset");

            Assert.That(data.MinStartingMoney, Is.GreaterThan(0f));
            Assert.That(data.DefaultStartingMoney, Is.InRange(data.MinStartingMoney, data.MaxStartingMoney));
            Assert.That(data.MaxStartingMoney, Is.GreaterThan(data.MinStartingMoney));
        }

        [TestCase("Empire", TestMiningFacilities.TIBANNA_GAS_STATION)]
        [TestCase("Rebellion", TestMiningFacilities.TIBANNA_GAS_STATION)]
        [TestCase("Underworld", TestMiningFacilities.TIBANNA_GAS_STATION)]
        [TestCase("Republic", TestMiningFacilities.COMMON_MINER)]
        [TestCase("Separatist", TestMiningFacilities.COMMON_MINER)]
        public void MiningRoster_HasOnlyItsFactionFacility(string faction, MiningFacilityType expected)
        {
            Assert.That(CreateRoster(faction).MiningFacilities.Keys, Is.EquivalentTo(new[] { expected }));
        }

        [Test]
        public void TibannaGasStation_PreservesMiningEconomyAndHealth()
        {
            MiningFacilityCatalog catalog = Load<MiningFacilityCatalog>(SHARED_PATH + "MiningFacilityCatalog.asset");
            FactionData original = catalog.Get(TestMiningFacilities.COMMON_MINER);
            FactionData tibanna = catalog.Get(TestMiningFacilities.TIBANNA_GAS_STATION);
            Assert.That(tibanna.Price, Is.EqualTo(original.Price));
            Assert.That(tibanna.BuildTime, Is.EqualTo(original.BuildTime));
            Assert.That(tibanna.MaxCount, Is.EqualTo(original.MaxCount));
            Assert.That(tibanna.AvailableLevel, Is.EqualTo(original.AvailableLevel));
            Assert.That(tibanna.UnitCapacity, Is.EqualTo(original.UnitCapacity));
            MiningFacilityData originalData = Load<MiningFacilityData>(
                "Assets/Settings/Data/Models/MiningFacilities/MiningFacilityData.asset");
            MiningFacilityData tibannaData = Load<MiningFacilityData>(
                "Assets/Settings/Data/Models/MiningFacilities/TibannaGasStationData.asset");
            Assert.That(tibannaData.Income, Is.EqualTo(originalData.Income));
            Assert.That(tibannaData.ComponentData.Hull, Is.EqualTo(originalData.ComponentData.Hull));
            Assert.That(tibannaData.ComponentData.Shields, Is.EqualTo(originalData.ComponentData.Shields));
            Assert.That(tibannaData.ComponentData.ShieldRegenerateValue,
                Is.EqualTo(originalData.ComponentData.ShieldRegenerateValue));
            Assert.That(tibannaData.ComponentData.ShieldRegenerateDelay,
                Is.EqualTo(originalData.ComponentData.ShieldRegenerateDelay));
            Assert.That(tibannaData.ComponentData.SpawnBlockRadius, Is.EqualTo(originalData.ComponentData.SpawnBlockRadius));
        }

        [Test]
        [Category("Networking")]
        public void ClientIncome_UsesHostSnapshotsDespiteLocalProviderAndResearchChanges()
        {
            const float FACILITY_BASE_INCOME = 60f;
            FactionRoster roster = CreateRoster("Empire");
            StationLevelData levels = Load<StationLevelData>(SHARED_PATH + "StationLevelData.asset");
            EconomyData data = Load<EconomyData>("Assets/Settings/Data/Economy/EconomyData.asset");
            var players = TestPlayers.CreateTeamGame();
            var owner = players.Get(TestPlayers.Human);
            var ally = players.Get(TestPlayers.Ally);
            var hostRegistry = new PlayerRegistry();
            var hostResearch = new FactionResearchModel(roster);
            var allyResearch = new FactionResearchModel(roster);
            var clientResearch = new FactionResearchModel(roster);
            var hostMoney = new EconomyModel(data, 500f);
            var clientMoney = new EconomyModel(data, 100f);
            var host = new EconomyService(hostMoney, data, new BattleStateNotifier(),
                hostRegistry, owner, hostResearch);
            var allyEconomy = new EconomyService(new EconomyModel(data, 500f), data, new BattleStateNotifier(),
                hostRegistry, ally, allyResearch);
            var client = new EconomyService(clientMoney, data, new BattleStateNotifier(),
                new PlayerRegistry(), owner, clientResearch);
            var hostState = new PlayerEconomyReplicatedState(new ReplicatedStateRegistry(), null, owner,
                hostMoney, host, new ProductionModel(levels, roster), null, hostResearch, null, roster, levels);
            var clientState = new PlayerEconomyReplicatedState(new ReplicatedStateRegistry(), null, owner,
                clientMoney, client, new ProductionModel(levels, roster), null, clientResearch, null, roster, levels);
            var mineObject = new GameObject("Allied mine");
            var construction = mineObject.AddComponent<ConstructionComponent>();
            // AddComponent leaves the serialized array null; resizing a null array to 0 through SerializedObject
            // is a no-op, so assign the empty renderer list directly.
            typeof(ConstructionComponent).GetField("renderers", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(construction, new Renderer[0]);
            construction.Begin(0f);
            var hostMine = new TeamIncomeSource(FACILITY_BASE_INCOME, construction, allyResearch,
                players, hostRegistry, ally.Id);
            host.Initialize();
            allyEconomy.Initialize();
            client.Initialize();
            client.FollowHost();
            try
            {
                hostMine.Register();
                hostResearch.Complete(TestResearch.INCREASED_STATION_INCOME);
                allyResearch.Complete(TestResearch.INCREASED_PRODUCTION);
                float incomeAtMoneyChanged = -1f;
                clientMoney.OnMoneyChanged += _ => incomeAtMoneyChanged = client.TotalIncome;
                clientState.Apply(hostState.Capture());
                float hostWithMine = host.TotalIncome;
                float facilityShare = FACILITY_BASE_INCOME / 2f;
                float researchBonus = facilityShare * (allyResearch.IncomeMultiplier - 1f);
                Assert.That(client.TotalIncome, Is.EqualTo(hostWithMine).Within(0.0001f));
                Assert.That(client.IncomeBreakdown, Is.EqualTo(host.IncomeBreakdown));
                Assert.That(client.IncomeBreakdown.Facilities, Is.EqualTo(facilityShare + researchBonus).Within(0.0001f));
                Assert.That(client.IncomeBreakdown.FacilityResearchBonus, Is.EqualTo(researchBonus).Within(0.0001f));
                Assert.That(incomeAtMoneyChanged, Is.EqualTo(host.TotalIncome));
                Assert.That(clientMoney.Money, Is.EqualTo(500f));

                var clientMine = new FixedIncomeProvider();
                client.AddProvider(clientMine);
                clientResearch.Complete(TestResearch.INCREASED_STATION_INCOME);
                client.RemoveProvider(clientMine);
                Assert.That(client.TotalIncome, Is.EqualTo(host.TotalIncome),
                    "Local provider and research changes must not overwrite the host's income.");
                Assert.That(client.IncomeBreakdown, Is.EqualTo(host.IncomeBreakdown));
                client.Tick();
                Assert.That(clientMoney.Money, Is.EqualTo(500f), "A client must not pay income locally.");
                Assert.That(clientMoney.IncomeTimeLeft, Is.Zero);

                hostMine.Release();
                clientState.Apply(hostState.Capture());
                Assert.That(host.TotalIncome, Is.EqualTo(hostWithMine - facilityShare - researchBonus).Within(0.0001f));
                Assert.That(client.TotalIncome, Is.EqualTo(host.TotalIncome),
                    "The next snapshot must reflect income lost when a host-side mine is destroyed.");
                Assert.That(client.IncomeBreakdown.Facilities, Is.Zero);
                Assert.That(client.IncomeBreakdown.FacilityResearchBonus, Is.Zero);
                Assert.That(incomeAtMoneyChanged, Is.EqualTo(host.TotalIncome));
            }
            finally
            {
                client.LateDispose();
                hostMine.Release();
                allyEconomy.LateDispose();
                host.LateDispose();
                Object.DestroyImmediate(mineObject);
            }
        }

        private static float TierMultiplier(FactionRoster roster, ResearchType line, int tier, ResearchStat stat) =>
            roster.ResearchLines[line].Tiers[tier - 1].Effects.Where(effect => effect.Stat == stat)
                .Aggregate(1f, (multiplier, effect) => multiplier * effect.Multiplier);

        private static FactionRoster CreateRoster(string faction)
        {
            return new FactionRoster(
                Load<FactionDefinition>($"Assets/Settings/Data/Factions/{faction}/{faction}Faction.asset"),
                Load<MiningFacilityCatalog>(SHARED_PATH + "MiningFacilityCatalog.asset"),
                Load<DefendPlatformCatalog>(SHARED_PATH + "DefendPlatformCatalog.asset"),
                Load<SuperWeaponCatalog>(SHARED_PATH + "SuperWeaponCatalog.asset"),
                new BattleRules(100), null, null);
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private sealed class FixedIncomeProvider : IIncomeProvider
        {
            public float Income => 60f;
        }

        private sealed class BattleStateNotifier : INotifier<BattleState>
        {
            public void AddObserver(IObserver<BattleState> observer) => observer.UpdateState(BattleState.Running);
            public void RemoveObserver(IObserver<BattleState> observer) { }
        }
    }
}
