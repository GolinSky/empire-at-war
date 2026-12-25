using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using System.Collections.Generic;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEngine;
using System.Reflection;
using System.Linq;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyUnitCommanderTests
    {
        [TestCase(BattleState.NotInitialized)]
        [TestCase(BattleState.Loading)]
        [TestCase(BattleState.Paused)]
        [TestCase(BattleState.Ended)]
        public void InitializeAndTick_BeforeBattleRuns_DoNotReadUnloadedMap(BattleState state)
        {
            GameObject view = new GameObject("Commander lifecycle zones");
            try
            {
                var zones = view.AddComponent<ReinforcementZonesSystem>();
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var battleState = new ReplayNotifier<BattleState>(state);
                var scheduler = new EnemyAiScheduler(battleState);
                var locator = new EntityLocator();
                var patrol = new EnemyPatrolService(new TeamIntelRegistry(), owner, new MapModel(),
                    null, Array.Empty<ICaptureSiteDirectory>(), null, null, locator, roster, new AiWorldSnapshot(locator));
                var orders = new FakeOrderService();
                EnemyStrategicContextBuilder context = CaptureBuilder(roster, new ZoneSource(roster),
                    new SiteSource(), new TestHazards());
                var commander = new EnemyUnitCommander(new ShipService(), zones, locator,
                    null, orders, new EnemyStrategicDecisionModel(), context, new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance),
                    owner, patrol, null, battleState, scheduler, UnlimitedFocusFireSlots.Instance,
                    new TestHitAndRunSettings(TestHitAndRunSettings.OFF), new TestHeroShips(), null, TestGameDefaults.Load());

                scheduler.Initialize();
                Assert.DoesNotThrow(commander.Initialize);
                try
                {
                    Assert.DoesNotThrow(() => scheduler.Step(10f));
                    Assert.DoesNotThrow(commander.Tick);
                    Assert.That(commander.HasDecision, Is.False);
                }
                finally
                {
                    commander.LateDispose();
                }

                try
                {
                    battleState.Set(BattleState.Running);
                    Assert.DoesNotThrow(() => scheduler.Step(10f), "Disposed commanders must unregister their work.");
                    Assert.DoesNotThrow(commander.Tick, "Disposed commanders must unsubscribe from battle state.");
                    Assert.That(commander.HasDecision, Is.False);
                }
                finally
                {
                    scheduler.LateDispose();
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(view);
            }
        }

        // Battle 20261222_182615: every decision row logged the defaults (1.00, False, True) instead of the group's values.
        [Test]
        public void FleetSnapshot_KeepsTheGroupsTradeCorrectionLateGameAndRetreatPoint()
        {
            const float TRADE_CORRECTION = 0.6f;
            var group = new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 3, enemyShipCount: 5, ownedCapturableZoneCount: 1, fleetAdvantage: 1f, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true, isLateGame: true,
                hasReachedRetreatPoint: false, tradeCorrection: TRADE_CORRECTION);

            EnemyStrategicSnapshot fleet = EnemyUnitCommander.ToFleetSnapshot(group, ownShipCount: 7);

            Assert.That(fleet.OwnShipCount, Is.EqualTo(7), "The row counts the whole fleet.");
            Assert.That(fleet.TradeCorrection, Is.EqualTo(TRADE_CORRECTION));
            Assert.That(fleet.IsLateGame, Is.True);
            Assert.That(fleet.HasReachedRetreatPoint, Is.False);
        }

        [Test]
        public void PatrolShipSelectsCheapestCorvetteAndReleasesForDefense()
        {
            const string SHARED_DATA = "Assets/Settings/Data/Factions/Shared/";
            var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(SHARED_DATA + "FactionCatalog.asset");
            var definition = UnityEngine.Object.Instantiate(catalog.Get(TestFactions.EMPIRE));
            try
            {
                var roster = new FactionRoster(definition,
                    AssetDatabase.LoadAssetAtPath<MiningFacilityCatalog>(SHARED_DATA + "MiningFacilityCatalog.asset"),
                    AssetDatabase.LoadAssetAtPath<DefendPlatformCatalog>(SHARED_DATA + "DefendPlatformCatalog.asset"),
                    AssetDatabase.LoadAssetAtPath<SuperWeaponCatalog>(SHARED_DATA + "SuperWeaponCatalog.asset"),
                    new BattleRules(100), null, null);
                var faction = new EnemyFactionModel(null, roster);
                ShipType[] types = definition.Ships.Keys.Take(3).ToArray();
                int[] prices = { 500, 100, 1 };
                var locator = new EntityLocator();
                var ships = new List<IShipEntity>();
                for (int i = 0; i < types.Length; i++)
                {
                    typeof(FactionData).GetField("<Price>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(definition.Ships[types[i]], prices[i]);
                    locator.AddEntity(new FakeEntity(new FakeHealthModel(null)
                        { ShipClass = i == 2 ? ShipClass.Capital : ShipClass.Corvette }, TestPlayers.Enemy, i + 1)
                        { UnitTypeId = UnitTypeId.Ship(types[i]) });
                    ships.Add(new FakeShip(Vector3.zero, i + 1));
                }
                PlayerSlot owner = TestPlayers.CreateDuel().Get(TestPlayers.Enemy);
                var patrol = new EnemyPatrolService(new TeamIntelRegistry(), owner, null, null,
                    Array.Empty<ICaptureSiteDirectory>(), null, null, locator, null, new AiWorldSnapshot(locator));
                var controller = new EnemyPatrolShipController(patrol, null, faction, locator, null, owner, null, null);
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var selected = (IShipEntity)typeof(EnemyPatrolShipController).GetMethod("FindCheapest", flags)
                    .Invoke(controller, new object[] { ships });
                Assert.That(selected, Is.SameAs(ships[1]), "The cheaper capital ship cannot displace a corvette patrol.");
                typeof(EnemyPatrolShipController).GetField("_ship", flags).SetValue(controller, selected);

                Assert.That(controller.Select(ships, true), Is.Null);
                Assert.That(typeof(EnemyPatrolShipController).GetField("_ship", flags).GetValue(controller), Is.Null);
            }
            finally { UnityEngine.Object.DestroyImmediate(definition); }
        }

        [TestCase(false, true, false)]
        [TestCase(true, true, false)]
        [TestCase(true, false, false)]
        [TestCase(false, true, true)]
        public void ReinforcementRally_CachedDecisionSkipsRemovedEntities(bool removeStation, bool keepFleet,
            bool recovery)
        {
            GameObject stationView = new GameObject("Reinforcement rally station");
            GameObject targetView = new GameObject("Local rally target");
            try
            {
                stationView.transform.position = Vector3.forward * 100f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                EntityLocator locator = new EntityLocator();
                FakeEntity station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 1);
                FakeEntity survivor = new FakeEntity(new FakeHealthModel(null), TestPlayers.Enemy, 2);
                locator.AddEntity(station);
                locator.AddEntity(survivor);
                EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster),
                    new SiteSource(), new TestHazards());
                FakeOrderService orders = new FakeOrderService();
                EnemyUnitCommander commander = new EnemyUnitCommander(null, null, locator, null, orders,
                    new EnemyStrategicDecisionModel(), builder, new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance),
                    roster.Get(TestPlayers.Enemy), null, null, null,
                    new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running)), UnlimitedFocusFireSlots.Instance,
                    new TestHitAndRunSettings(TestHitAndRunSettings.OFF), new TestHeroShips(), null, TestGameDefaults.Load());
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var planner = (EnemyShipTaskGroupPlanner)typeof(EnemyUnitCommander)
                    .GetField("_taskGroups", flags).GetValue(commander);
                EnemyShipTaskGroup group = planner.Groups[0];
                group.Ships.Add(new FakeShip(Vector3.right * 20f, survivor.Id));
                group.Ships.Add(new FakeShip(Vector3.right * 1000f, 3));
                targetView.transform.position = Vector3.right * 200f;
                FakeEntity target = new FakeEntity(new FakeHealthModel(targetView.transform), TestPlayers.Human, 4);
                if (keepFleet)
                {
                    locator.AddEntity(target);
                }

                var snapshot = new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyEnemyFleet,
                    EnemyAiDifficulty.UltraHard, 2, 1, 0, 1f, 1f, false, false, true,
                    hasStationPressure: true, recoveryMode: recovery);
                typeof(EnemyShipTaskGroup).GetProperty(nameof(EnemyShipTaskGroup.Decision)).SetValue(group,
                    new EnemyStrategicDecision("test", EnemyStrategicState.EngageLocal, 2));
                var context = new EnemyStrategicContext(group.Ships, null, null, station, snapshot,
                    Vector3.zero, null, null, localThreatTarget: target);
                typeof(EnemyShipTaskGroup).GetProperty(nameof(EnemyShipTaskGroup.Context)).SetValue(group, context);
                typeof(EnemyUnitCommander).GetField("_hasDecision", flags).SetValue(commander, true);

                if (removeStation)
                {
                    locator.RemoveEntity(station);
                    UnityEngine.Object.DestroyImmediate(stationView);
                }
                if (!keepFleet)
                {
                    locator.RemoveEntity(survivor);
                }

                bool hasRally = commander.TryGetReinforcementRally(out Vector3 rally, out bool defendHome);

                bool shouldDefend = !removeStation;
                Assert.That(hasRally, Is.EqualTo(shouldDefend || keepFleet));
                Assert.That(defendHome, Is.EqualTo(shouldDefend));
                Assert.That(rally, Is.EqualTo(shouldDefend ? Vector3.forward * 100f :
                    keepFleet ? Vector3.right * 200f : Vector3.zero));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(targetView);
                if (stationView != null)
                {
                    UnityEngine.Object.DestroyImmediate(stationView);
                }
            }
        }

        [TestCase("FindClosestKnownShip")]
        [TestCase("FindLocalThreat")]
        public void TargetSelection_PrefersSafeShipOverCloserIonStormTarget(string selector)
        {
            GameObject view = new GameObject("Hazard target test");
            SpaceHazardData data = ScriptableObject.CreateInstance<SpaceHazardData>();
            try
            {
                SerializedObject serialized = new SerializedObject(data);
                serialized.FindProperty("<DisablesShields>k__BackingField").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                EntityLocator locator = new EntityLocator();
                FakeEntity hazardous = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 1);
                FakeEntity safe = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 2);
                locator.AddEntity(hazardous);
                locator.AddEntity(safe);
                TeamIntelRegistry registry = new TeamIntelRegistry();
                HostileIntelModel intel = registry.Get(owner.Team);
                intel.Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                    new FormationPoint(10f, 0f), 1f, 0f, 1f, 0f));
                intel.Report(new HostileSighting(2, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                    new FormationPoint(15f, 0f), 1f, 0f, 1f, 0f));
                TestHazards hazards = new TestHazards
                {
                    Sources = new IHazardSource[]
                    {
                        TestHazards.CreateEllipse(data, new Vector3(10f, 0f, 0f), Vector3.right, 2f, 2f)
                    }
                };
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null, registry,
                    new VisionService(roster, false, () => 0f), owner, null, hazards, null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                builder.Targets.LocalThreat = hazardous;
                // The storm matters only to a group that relies on shields more than its shieldless targets.
                builder.Group.ShieldShare = 1f;
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod(selector, flags);
                Assert.That(find.Invoke(builder.Targets, new object[] { Vector3.zero, 0f }), Is.SameAs(safe));
                hazards.Sources = Array.Empty<IHazardSource>();
                Assert.That(find.Invoke(builder.Targets, new object[] { Vector3.zero, 0f }), Is.SameAs(hazardous));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(view);
            }
        }

        [TestCase(BattleState.NotInitialized)]
        [TestCase(BattleState.Loading)]
        [TestCase(BattleState.Paused)]
        [TestCase(BattleState.Ended)]
        public void SquadronCommander_OutsideRunning_TracksRestoredSquadronsWithoutReadingMap(BattleState state)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var battleState = new ReplayNotifier<BattleState>(state);
            var scheduler = new EnemyAiScheduler(battleState);
            var locator = new EntityLocator();
            var snapshot = new AiWorldSnapshot(locator);
            var intel = new TeamIntelRegistry();
            var patrol = new EnemyPatrolService(intel, owner, new MapModel(),
                null, Array.Empty<ICaptureSiteDirectory>(), null, null, locator, roster, snapshot);
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            profiles.Add(UnitTypeId.Squadron(TestUnits.VULTURE), new UnitCombatProfile(ShipClass.Fighter,
                1f, 0f, Array.Empty<float>(), Array.Empty<float>(), Array.Empty<float>(), Array.Empty<UnitCombatProfile>()));
            var squadron = new FakeSquadron(1, owner.Id);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(),
                null, locator, roster, null, catalog, null, intel, owner, patrol, null, battleState, snapshot, scheduler, null, UnlimitedFocusFireSlots.Instance);

            commander.Initialize();
            try
            {
                Assert.DoesNotThrow(commander.Tick);
                Assert.DoesNotThrow(() => commander.Command(squadron, TestUnits.VULTURE));
                Assert.That(squadron.ReleaseListeners, Is.EqualTo(1), "Restored squadrons must remain tracked.");
                Assert.That(squadron.OrdersReceived, Is.Zero);
                Assert.That(patrol.Memory.Entries, Is.Empty);

                battleState.Set(BattleState.Running);
                battleState.Set(state);
                Assert.DoesNotThrow(commander.Tick, "Leaving Running must suspend decisions again.");
            }
            finally
            {
                commander.LateDispose();
            }

            Assert.That(squadron.ReleaseListeners, Is.Zero);
            battleState.Set(BattleState.Running);
            Assert.DoesNotThrow(commander.Tick, "Disposed commanders must unsubscribe from battle state.");
        }

        [Test]
        public void ReserveSquadrons_AreTrackedOnceAndRejoinAfterPoolReuse()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EntityLocator locator = new EntityLocator();
            FakeSquadron reserve = new FakeSquadron(1, TestPlayers.Enemy);
            FakeSquadron friendly = new FakeSquadron(2, TestPlayers.Human);
            locator.AddEntity(reserve);
            locator.AddEntity(friendly);
            UnitCombatProfileCatalog catalog = new UnitCombatProfileCatalog(null, null, null, null);
            UnitCombatProfile profile = new UnitCombatProfile(ShipClass.Fighter, 1f, 0f,
                Array.Empty<float>(), Array.Empty<float>(), Array.Empty<float>(), Array.Empty<UnitCombatProfile>());
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            profiles.Add(UnitTypeId.Squadron(TestUnits.VULTURE), profile);
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            EnemySquadronCommander commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), null, locator, roster,
                null, catalog, null, new TeamIntelRegistry(), roster.Get(TestPlayers.Enemy), null, null,
                battleState, new AiWorldSnapshot(locator), new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            try
            {
                commander.TrackOwnedSquadrons();
                commander.TrackOwnedSquadrons();
                commander.Track(reserve, TestUnits.VULTURE);
                Assert.That(tracked.Keys, Is.EquivalentTo(new[] { reserve }));
                Assert.That(tracked[reserve].Profile, Is.SameAs(profile));
                Assert.That(reserve.ReleaseListeners, Is.EqualTo(1));

                locator.RemoveEntity(reserve);
                reserve.Release();
                Assert.That(tracked, Is.Empty);
                Assert.That(reserve.ReleaseListeners, Is.Zero);
                locator.AddEntity(reserve);
                commander.TrackOwnedSquadrons();
                Assert.That(tracked.Keys, Is.EquivalentTo(new[] { reserve }));
                Assert.That(reserve.ReleaseListeners, Is.EqualTo(1));
            }
            finally { commander.LateDispose(); }
            Assert.That(reserve.ReleaseListeners, Is.Zero);
        }

        [Test]
        public void HangarSquadrons_KeepEscortingTheirCarrier_WhileStationPurchasesTakeOrders()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EntityLocator locator = new EntityLocator();
            FakeSquadron hangar = new FakeSquadron(1, TestPlayers.Enemy) { CurrentOrder = UnitOrderType.Guard };
            locator.AddEntity(hangar);
            UnitCombatProfileCatalog catalog = new UnitCombatProfileCatalog(null, null, null, null);
            UnitCombatProfile profile = new UnitCombatProfile(ShipClass.Fighter, 1f, 0f,
                Array.Empty<float>(), Array.Empty<float>(), Array.Empty<float>(), Array.Empty<UnitCombatProfile>());
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            profiles.Add(UnitTypeId.Squadron(TestUnits.VULTURE), profile);
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            EnemySquadronCommander commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), null, locator, roster,
                null, catalog, null, new TeamIntelRegistry(), roster.Get(TestPlayers.Enemy), null, null,
                battleState, new AiWorldSnapshot(locator), new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            FakeSquadron purchased = new FakeSquadron(2, TestPlayers.Enemy);
            try
            {
                commander.TrackOwnedSquadrons();
                commander.Track(purchased, TestUnits.VULTURE);

                Assert.That(tracked[hangar].IsHangarLaunched, Is.True);
                Assert.That(tracked[purchased].IsHangarLaunched, Is.False);

                commander.IssueOrder(hangar);
                Assert.That(hangar.OrdersReceived, Is.Zero, "A guarding hangar squadron must stay with its carrier.");
            }
            finally { commander.LateDispose(); }
        }

[TestCase(1, true, false, false)]
        [TestCase(2, true, false, true)]
        [TestCase(1, false, false, true)]
        [TestCase(2, true, true, false)]
        public void SquadronScout_LeavesAvailableSquadronToCapture(
            int squadronCount, bool hasMine, bool secondGuardsCarrier, bool expectsScout)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            Vector3 minePosition = Vector3.right * 20f;
            SiteSource sites = hasMine
                ? new SiteSource(new CaptureSiteStub(minePosition))
                : new SiteSource();
            var locator = new EntityLocator();
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            var snapshot = new AiWorldSnapshot(locator);
            // Capture targets are rated against known hostiles, so the commander needs a force builder.
            var commander = new EnemySquadronCommander(SiteObjectives(sites, roster), new ZoneSource(roster), locator, roster,
                new ForceCompositionBuilder(locator, null, snapshot), null, new ScoutPlacement(), new TeamIntelRegistry(),
                roster.Get(TestPlayers.Enemy), null, null,
                battleState, snapshot, new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            var fighter = new UnitCombatProfile(ShipClass.Fighter, 1f, 0f, new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            for (int i = 0; i < squadronCount; i++)
            {
                var squadron = new FakeSquadron(i + 1, TestPlayers.Enemy) { CurrentOrder = UnitOrderType.Guard };
                tracked.Add(squadron, i == 1 && secondGuardsCarrier
                    ? new CommandedSquadron(fighter, null, squadron)
                    : new CommandedSquadron(fighter, null));
            }

            commander.GroupPlanner.CollectCaptureTargets();
            commander.GroupPlanner.UpdateGroups();
            commander.GroupPlanner.AssignCaptureTargets();

            ISquadronFacade scout = commander.Assignments.Scout;
            EnemySquadronCaptureAssignments assignments = commander.Assignments.CaptureAssignments;
            Assert.That(scout != null, Is.EqualTo(expectsScout));
            int capturers = 0;
            foreach (ISquadronFacade squadron in tracked.Keys)
            {
                if (!assignments.TryGetTarget(squadron, out Vector3 target))
                {
                    continue;
                }

                Assert.That(squadron, Is.Not.SameAs(scout));
                Assert.That(target, Is.EqualTo(minePosition));
                capturers++;
            }
            Assert.That(capturers, Is.EqualTo(hasMine ? 1 : 0));
        }

        // P5 (user 2026-12-09): a hero wing never captures: it joins no wing group, gets no capture target and does not
        // take the wing scout seat; the fighter beside it captures the mine.
        [Test]
        public void HeroWing_IsNeverGrouped_NorGivenACaptureTarget()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            Vector3 minePosition = Vector3.right * 20f;
            SiteSource sites = new SiteSource(new CaptureSiteStub(minePosition));
            var locator = new EntityLocator();
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            var snapshot = new AiWorldSnapshot(locator);
            var commander = new EnemySquadronCommander(SiteObjectives(sites, roster), new ZoneSource(roster), locator, roster,
                new ForceCompositionBuilder(locator, null, snapshot), null, new ScoutPlacement(), new TeamIntelRegistry(),
                roster.Get(TestPlayers.Enemy), null, null,
                battleState, snapshot, new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            var heroProfile = new UnitCombatProfile(ShipClass.HeroStrikecraft, 1f, 0f,
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            var fighterProfile = new UnitCombatProfile(ShipClass.Fighter, 1f, 0f, new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            var hero = new FakeSquadron(1, TestPlayers.Enemy);
            var fighter = new FakeSquadron(2, TestPlayers.Enemy);
            tracked.Add(hero, new CommandedSquadron(heroProfile, null));
            tracked.Add(fighter, new CommandedSquadron(fighterProfile, null));

            commander.GroupPlanner.CollectCaptureTargets();
            commander.GroupPlanner.UpdateGroups();
            commander.GroupPlanner.AssignCaptureTargets();

            EnemySquadronCaptureAssignments assignments = commander.Assignments.CaptureAssignments;
            Assert.That(commander.Assignments.IsGrouped(hero), Is.False);
            Assert.That(commander.Assignments.CaptureSquadrons.Contains(hero), Is.False);
            Assert.That(assignments.TryGetTarget(hero, out _), Is.False);
            Assert.That(commander.Assignments.Scout, Is.Not.SameAs(hero));
            Assert.That(assignments.TryGetTarget(fighter, out Vector3 target), Is.True);
            Assert.That(target, Is.EqualTo(minePosition));
        }

        /// <summary>
        /// One hero wing under a squadron commander with a patrol service and a zone scout target, no own ships and no
        /// known hostiles.
        /// </summary>
        private static (EnemySquadronCommander Commander, FakeSquadron Hero, HostileIntelModel Intel, Vector3 ScoutTarget)
            HeroWingCommander()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var locator = new EntityLocator();
            var intel = new TeamIntelRegistry();
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            var snapshot = new AiWorldSnapshot(locator);
            var patrol = new EnemyPatrolService(intel, owner, null, null, Array.Empty<ICaptureSiteDirectory>(), null, null,
                locator, null, snapshot);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), new ZoneSource(roster),
                locator, roster, new ForceCompositionBuilder(locator, null, snapshot), null, new ScoutPlacement(), intel,
                owner, patrol, null, battleState, snapshot, new EnemyAiScheduler(battleState), null,
                UnlimitedFocusFireSlots.Instance);
            Vector3 scoutTarget = Vector3.forward * 3000f;
            commander.SetZoneScoutTarget(scoutTarget);
            var heroProfile = new UnitCombatProfile(ShipClass.HeroStrikecraft, 1f, 0f,
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            var hero = new FakeSquadron(1, TestPlayers.Enemy);
            commander.Assignments.Squadrons.Add(hero, new CommandedSquadron(heroProfile, null));
            return (commander, hero, intel.Get(owner.Team), scoutTarget);
        }

        // P5: with no hostile ship known a hero wing scouts: it flies the scout target a bought scout fighter gets.
        [Test]
        public void HeroWingDuty_ScoutsWhileNoHostileFleetIsKnown()
        {
            var (commander, hero, _, scoutTarget) = HeroWingCommander();

            commander.HeroWingDuty.Assign(BattleClock.CurrentElapsed);

            Assert.That(commander.HeroWingDuty.GetDuty(hero), Is.EqualTo(EnemyHeroWingDuty.DUTY_SCOUT));
            Assert.That(commander.HeroWingDuty.TryGetOrder(hero, out IEntity target, out Vector3 point), Is.True);
            Assert.That(target, Is.Null);
            Assert.That(point, Is.EqualTo(scoutTarget));
        }

        // P5 + rule 8: a known hostile fleet turns a scouting hero wing into a striker only after the duty hold; it
        // strikes the strongest known hostile ship there.
        [Test]
        public void HeroWingDuty_StrikesTheStrongestKnownShip_AfterTheDutyHold()
        {
            var (commander, hero, intel, _) = HeroWingCommander();
            float start = BattleClock.CurrentElapsed;
            commander.HeroWingDuty.Assign(start);
            Assume.That(commander.HeroWingDuty.GetDuty(hero), Is.EqualTo(EnemyHeroWingDuty.DUTY_SCOUT));
            var weak = new FormationPoint(1000f, 0f);
            var strong = new FormationPoint(1200f, 0f);
            void Report(float seenAt)
            {
                intel.Report(new HostileSighting(10, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human, weak, 100f, 0f,
                    1f, seenAt));
                intel.Report(new HostileSighting(11, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human, strong, 5000f,
                    0f, 1f, seenAt));
            }

            Report(start + 1f);
            commander.HeroWingDuty.Assign(start + 1f);
            Assert.That(commander.HeroWingDuty.GetDuty(hero), Is.EqualTo(EnemyHeroWingDuty.DUTY_SCOUT),
                "The duty hold keeps the wing scouting.");

            float afterHold = start + EnemyHeroWingDuty.DUTY_HOLD_SECONDS + 1f;
            Report(afterHold);
            commander.HeroWingDuty.Assign(afterHold);
            Assert.That(commander.HeroWingDuty.GetDuty(hero), Is.EqualTo(EnemyHeroWingDuty.DUTY_STRIKE));
            Assert.That(commander.HeroWingDuty.TryGetOrder(hero, out _, out Vector3 point), Is.True);
            Assert.That(point, Is.EqualTo(FormationConversion.ToVector(strong)));
            Assert.That(commander.Assignments.CaptureAssignments.TryGetTarget(hero, out _), Is.False);
        }

        // P5: the duty is the hero wing's only; ordinary wings get none.
        [Test]
        public void HeroWingDuty_GivesOrdinaryWingsNoDuty()
        {
            var (commander, _, _, _) = HeroWingCommander();
            var fighterProfile = new UnitCombatProfile(ShipClass.Fighter, 1f, 0f, new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            var fighter = new FakeSquadron(2, TestPlayers.Enemy);
            commander.Assignments.Squadrons.Add(fighter, new CommandedSquadron(fighterProfile, null));

            commander.HeroWingDuty.Assign(BattleClock.CurrentElapsed);

            Assert.That(commander.HeroWingDuty.GetDuty(fighter), Is.Null);
            Assert.That(commander.HeroWingDuty.TryGetOrder(fighter, out _, out _), Is.False);
        }

        [TestCase(true, true, 3, 1)]
        [TestCase(false, true, 0, 0)]
        [TestCase(false, false, 2, 2)]
        public void SquadronRaid_OuterGroupsRaidTogether_OneMinePerGroup(bool bombers, bool outerZoneLeft,
            int expectedRaids, int expectedMines)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var intel = new TeamIntelRegistry();
            var locator = new EntityLocator();
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            // Without a zone left to take, both outer zones are already held by the AI.
            var zones = outerZoneLeft
                ? new ZoneSource(roster, 1, Vector3.right * 100f, Vector3.forward * 200f, Vector3.left * 300f)
                : new ZoneSource(roster, new[] { TestPlayers.Enemy, TestPlayers.Enemy },
                    Vector3.right * 100f, Vector3.left * 300f);
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Structure] = 10f;
            var profile = new UnitCombatProfile(bombers ? ShipClass.Bomber : ShipClass.Fighter, 100f, 0f, damage,
                damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            // Raiders are rated together at their current strength, so the catalog knows the wing type.
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                .Add(UnitTypeId.Squadron(TestUnits.VULTURE), profile);
            var snapshot = new AiWorldSnapshot(locator);
            var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), zones, locator, roster,
                forces, catalog, new ScoutPlacement(), intel, owner, null,
                new EnemyPatrolSafety(intel, locator, roster, owner, null, null, null, forces), battleState,
                snapshot, new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            var centerMine = new FakeEntity(new FakeHealthModel(null), TestPlayers.Human, 20) { IsMine = true, IsUnit = false };
            var outerMine = new FakeEntity(new FakeHealthModel(null), TestPlayers.Human, 21) { IsMine = true, IsUnit = false };
            locator.AddEntity(centerMine);
            locator.AddEntity(outerMine);
            intel.Get(owner.Team).ReportMine(new HostileSighting(centerMine.Id, default, centerMine.Owner,
                new FormationPoint(0f, 200f), 100f, 0f, 1f, BattleClock.CurrentElapsed));
            intel.Get(owner.Team).ReportMine(new HostileSighting(outerMine.Id, default, outerMine.Owner,
                new FormationPoint(0f, 300f), 100f, 0f, 1f, BattleClock.CurrentElapsed));
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            for (int i = 0; i < 3; i++)
            {
                var wing = new FakeSquadron(i + 1, owner.Id);
                locator.AddEntity(wing);
                tracked.Add(wing, new CommandedSquadron(profile, null));
            }

            // Same order as a decision pass: groups first, raiders before capture targets.
            commander.GroupPlanner.CollectCaptureTargets();
            commander.GroupPlanner.UpdateGroups();
            commander.RaidPlanner.AssignRaiders();
            commander.GroupPlanner.AssignCaptureTargets();

            Dictionary<ISquadronFacade, HostileSighting> raids = commander.Assignments.Raids;
            Assert.That(raids.Count, Is.EqualTo(expectedRaids));
            Assert.That(raids.Values.Select(raid => raid.EntityId).Distinct().Count(), Is.EqualTo(expectedMines),
                "A group's raiders go to one mine together; two groups never take the same mine.");
            List<EnemyWingGroup> outer = commander.Assignments.OuterGroups;
            Assert.That(raids.Keys, Is.SubsetOf(outer.SelectMany(group => group.Members)
                    .Concat(commander.Assignments.CenterGroup.Members)), "Only group wings raid.");
            EnemySquadronCaptureAssignments assignments = commander.Assignments.CaptureAssignments;
            Assert.That(raids.Keys.Count(squadron => assignments.TryGetTarget(squadron, out _)), Is.Zero);
        }

        [Test]
        public void WingGroups_CenterTakesItsWingsFirst_ThenEveryOuterZoneOne_TheNearerOneItsSecond_BombersToTheCenter()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var locator = new EntityLocator();
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            var snapshot = new AiWorldSnapshot(locator);
            // Wings sit at the origin, the fallback home: the zone at x = 500 is the nearer outer zone.
            var zones = new ZoneSource(roster, 2, Vector3.left * 1500f, Vector3.right * 500f, Vector3.forward * 800f);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), zones,
                locator, roster, null, null, null, new TeamIntelRegistry(), roster.Get(TestPlayers.Enemy), null, null,
                battleState, snapshot, new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            var fighter = new UnitCombatProfile(ShipClass.Fighter, 1f, 0f, new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            var bomber = new UnitCombatProfile(ShipClass.Bomber, 1f, 0f, new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            int centerFirst = EnemyWingGroupPlanner.CENTER_FIRST_WINGS;
            var wings = new List<FakeSquadron>();
            for (int i = 0; i < centerFirst + 4; i++)
            {
                var wing = new FakeSquadron(i + 1, TestPlayers.Enemy);
                wings.Add(wing);
                tracked.Add(wing, new CommandedSquadron(i == centerFirst + 3 ? bomber : fighter, null));
            }
            commander.SetOuterWingCount(2);

            commander.GroupPlanner.UpdateGroups();

            List<EnemyWingGroup> outer = commander.Assignments.OuterGroups;
            EnemyWingGroup center = commander.Assignments.CenterGroup;
            Assert.That(outer.Count, Is.EqualTo(2), "One group per outer zone.");
            Assert.That(outer[0].HomeZone, Is.SameAs(zones.Zones[1]), "The nearer outer zone is listed first.");
            Assert.That(center.Members, Is.EquivalentTo(wings.Take(centerFirst).Append(wings[centerFirst + 3])),
                "User 2026-12-07: the center takes its capturing wings first; bombers work the center.");
            Assert.That(outer[0].Members, Is.EquivalentTo(new[] { wings[centerFirst], wings[centerFirst + 2] }));
            Assert.That(outer[1].Members, Is.EquivalentTo(new[] { wings[centerFirst + 1] }));

            tracked.Remove(wings[centerFirst + 1]);
            var replacement = new FakeSquadron(centerFirst + 10, TestPlayers.Enemy);
            tracked.Add(replacement, new CommandedSquadron(fighter, null));
            commander.GroupPlanner.UpdateGroups();
            Assert.That(outer[1].Members, Does.Contain(replacement), "A rebought wing rejoins the group that lost one.");
        }

        [Test]
        public void WingGroups_OuterGroupKeepsItsZoneUntilTheZoneIsTaken()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var locator = new EntityLocator();
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            var snapshot = new AiWorldSnapshot(locator);
            Vector3 far = Vector3.left * 1500f;
            Vector3 near = Vector3.right * 500f;
            var zones = new ZoneSource(roster, -1, far, near);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), zones,
                locator, roster, null, null, null, new TeamIntelRegistry(), roster.Get(TestPlayers.Enemy), null, null,
                battleState, snapshot, new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            EnemySquadronCaptureAssignments assignments = commander.Assignments.CaptureAssignments;
            var fighter = new UnitCombatProfile(ShipClass.Fighter, 1f, 0f, new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            tracked.Add(new FakeSquadron(1, TestPlayers.Enemy), new CommandedSquadron(fighter, null));
            tracked.Add(new FakeSquadron(2, TestPlayers.Enemy), new CommandedSquadron(fighter, null));
            List<EnemyWingGroup> outer = commander.Assignments.OuterGroups;

            assignments.AddTarget(far);
            assignments.AddTarget(near);
            for (int pass = 0; pass < 3; pass++)
            {
                commander.GroupPlanner.UpdateGroups();
            }

            ReinforcementZone farZone = outer[1].Zone;

            assignments.ClearTargets();
            assignments.AddTarget(near);
            commander.GroupPlanner.UpdateGroups();

            Assert.That(farZone, Is.SameAs(zones.Zones[0]),
                "The far group keeps its zone across passes although the nearer zone also has targets.");
            Assert.That(outer[1].Zone, Is.Null,
                "Once its zone is taken the group never joins a zone another group works: it raids.");
        }

        [TestCase(false, false)]
        [TestCase(true, true)]
        public void HangarWings_LaunchedBesideTheStationAreFree_BesideACarrierTheyStay(bool carrierNearer,
            bool expectsCarrierWing)
        {
            GameObject stationView = new GameObject("Own station");
            try
            {
                stationView.transform.position = Vector3.right * 1000f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                var locator = new EntityLocator();
                locator.AddEntity(new FakeEntity(new FakeHealthModel(carrierNearer ? stationView.transform : null),
                    TestPlayers.Enemy, 10) { IsBase = true, IsUnit = false });
                if (carrierNearer)
                {
                    locator.AddEntity(new FakeEntity(new FakeHealthModel(null), TestPlayers.Enemy, 11));
                }

                var wing = new FakeSquadron(1, TestPlayers.Enemy) { CurrentOrder = UnitOrderType.Guard };
                locator.AddEntity(wing);
                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
                profiles.Add(UnitTypeId.Squadron(TestUnits.VULTURE), new UnitCombatProfile(ShipClass.Fighter, 1f, 0f, new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));
                var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
                var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), null, locator,
                    roster, null, catalog, null, new TeamIntelRegistry(), roster.Get(TestPlayers.Enemy), null, null,
                    battleState, new AiWorldSnapshot(locator), new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
                Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
                try
                {
                    commander.TrackOwnedSquadrons();

                    Assert.That(tracked[wing].IsHangarLaunched, Is.EqualTo(expectsCarrierWing));
                }
                finally { commander.LateDispose(); }
            }
            finally { UnityEngine.Object.DestroyImmediate(stationView); }
        }

        [Test]
        public void Escorts_ComeOnlyFromCarrierWings()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var locator = new EntityLocator();
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            float[] rates = new float[ForceComposition.ClassSlots];
            for (int i = 0; i < rates.Length; i++)
            {
                rates[i] = 10f;
            }

            var fighter = new UnitCombatProfile(ShipClass.Fighter, 100f, 0f, rates, rates,
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            profiles.Add(UnitTypeId.Squadron(TestUnits.VULTURE), fighter);
            var free = new FakeSquadron(1, TestPlayers.Enemy);
            var carrierWing = new FakeSquadron(2, TestPlayers.Enemy) { CurrentOrder = UnitOrderType.Guard };
            locator.AddEntity(free);
            locator.AddEntity(carrierWing);
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            var snapshot = new AiWorldSnapshot(locator);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), null, locator, roster,
                new ForceCompositionBuilder(locator, catalog, snapshot), catalog, null, new TeamIntelRegistry(),
                roster.Get(TestPlayers.Enemy), null, null, battleState, snapshot, new EnemyAiScheduler(battleState), null, UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            tracked.Add(free, new CommandedSquadron(fighter, null));
            tracked.Add(carrierWing, new CommandedSquadron(fighter, null, carrierWing));
            commander.Assignments.EscortTargets.Add(new FakeEntity(new FakeHealthModel(null), TestPlayers.Enemy, 20));
            commander.EscortPlanner.HostileStrikecraft.AddNew(fighter, false);

            commander.EscortPlanner.AssignEscorts();

            HashSet<ISquadronFacade> escorts = commander.Assignments.Escorts;
            Assert.That(escorts, Is.EquivalentTo(new ISquadronFacade[] { carrierWing }), "A free wing keeps capturing.");
        }

        [TestCase(1, false)]
        [TestCase(3, true)]
        public void SquadronRaid_BombersRaidAGuardedMineOnlyTogether(int bombers, bool expectsRaid)
        {
            GameObject mineView = new GameObject("Mine");
            GameObject satelliteView = new GameObject("Satellite");
            try
            {
                Vector3 zoneCenter = Vector3.right * 2000f;
                mineView.transform.position = Vector3.forward * 300f;
                satelliteView.transform.position = Vector3.forward * 300f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                var mine = new FakeEntity(new FakeHealthModel(mineView.transform), TestPlayers.Human, 20)
                    { IsMine = true, IsUnit = false };
                locator.AddEntity(mine);
                locator.AddEntity(new FakeEntity(new FakeHealthModel(satelliteView.transform) { Hull = 10f },
                    TestPlayers.Human, 21) { IsUnit = false, IsDefendPlatform = true });
                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                ((Dictionary<DefendPlatformType, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_platformProfiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                    .Add(TestDefendPlatforms.TURBOLASER_SATELLITE, Rated(ShipClass.Structure, 10f, 5f));
                UnitCombatProfile bomber = Rated(ShipClass.Bomber, 100f, 10f);
                ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                    .Add(UnitTypeId.Squadron(TestUnits.VULTURE), bomber);
                var snapshot = new AiWorldSnapshot(locator);
                var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
                var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
                var intel = new TeamIntelRegistry();
                intel.Get(owner.Team).ReportMine(new HostileSighting(mine.Id, default, mine.Owner,
                    new FormationPoint(0f, 300f), 100f, 0f, 1f, BattleClock.CurrentElapsed));
                var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(),
                    new ZoneSource(roster, -1, zoneCenter), locator, roster, forces, catalog, new ScoutPlacement(), intel,
                    owner, null, null, battleState, snapshot, new EnemyAiScheduler(battleState),
                    new VisionService(roster, false, () => 0f), UnlimitedFocusFireSlots.Instance);
                Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
                for (int i = 0; i < bombers; i++)
                {
                    var wing = new FakeSquadron(i + 1, owner.Id);
                    locator.AddEntity(wing);
                    tracked.Add(wing, new CommandedSquadron(bomber, null));
                }

                commander.GroupPlanner.CollectCaptureTargets();
                commander.GroupPlanner.UpdateGroups();
                commander.RaidPlanner.AssignRaiders();

                Dictionary<ISquadronFacade, HostileSighting> raids = commander.Assignments.Raids;
                if (expectsRaid)
                {
                    Assert.That(raids.Count, Is.EqualTo(bombers), "The bombers go in together.");
                    Assert.That(raids.Values.Select(raid => raid.EntityId), Is.All.EqualTo(mine.Id),
                        "Outside the group's zone the bombers raid the known mine, the satellite only covers it.");
                }
                else
                {
                    Assert.That(raids, Is.Empty, "A lone bomber does not fly into the satellite guarding the mine.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mineView);
                UnityEngine.Object.DestroyImmediate(satelliteView);
            }
        }

        // W19: a bomber wing with no raid attacks the hostile ship its own ships fight instead of holding.
        [TestCase(true)]
        [TestCase(false)]
        public void IdleBombers_TakeTheShipTargetOfTheOwnShipFight(bool shipsAttacking)
        {
            GameObject ownView = new GameObject("Own ship");
            GameObject hostileView = new GameObject("Hostile ship");
            try
            {
                hostileView.transform.position = Vector3.right * 400f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                var hostile = new FakeEntity(new FakeHealthModel(hostileView.transform), TestPlayers.Human, 41);
                var ownShip = new FakeEntity(new FakeHealthModel(ownView.transform), TestPlayers.Enemy, 40)
                {
                    CurrentOrder = shipsAttacking ? UnitOrderType.Attack : UnitOrderType.None,
                    AttackTarget = shipsAttacking ? hostile : null
                };
                locator.AddEntity(hostile);
                locator.AddEntity(ownShip);
                UnitCombatProfileCatalog catalog = VenatorCatalog();
                var snapshot = new AiWorldSnapshot(locator);
                var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
                var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(),
                    new ZoneSource(roster), locator, roster, new ForceCompositionBuilder(locator, catalog, snapshot),
                    catalog, new ScoutPlacement(), new TeamIntelRegistry(), owner, null, null, battleState, snapshot,
                    new EnemyAiScheduler(battleState), new VisionService(roster, false, () => 0f), UnlimitedFocusFireSlots.Instance);
                bool found = commander.RaidPlanner.TryFindShipFightTarget(Vector3.zero, out IEntity target);

                Assert.That(found, Is.EqualTo(shipsAttacking));
                Assert.That(target, shipsAttacking ? Is.SameAs(hostile) : Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(ownView);
                UnityEngine.Object.DestroyImmediate(hostileView);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WingGroups_HeldHomeZoneUnderAttackIsDefended_ElseTheGroupNeverSharesAZone(bool attacked)
        {
            GameObject satelliteView = new GameObject("Own satellite");
            try
            {
                Vector3 near = Vector3.right * 500f;
                Vector3 far = Vector3.left * 1500f;
                satelliteView.transform.position = near;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                locator.AddEntity(new FakeEntity(new FakeHealthModel(satelliteView.transform), TestPlayers.Enemy, 30)
                    { IsUnit = false });
                UnitCombatProfileCatalog catalog = VenatorCatalog();
                var snapshot = new AiWorldSnapshot(locator);
                var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
                var intel = new TeamIntelRegistry();
                if (attacked)
                {
                    intel.Get(owner.Team).Report(new HostileSighting(40, UnitTypeId.Ship(TestUnits.VENATOR),
                        TestPlayers.Human, new FormationPoint(near.x, near.z), 100f, 0f, 1f, BattleClock.CurrentElapsed));
                }

                var zones = new ZoneSource(roster, -1, far, near);
                var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
                var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), zones,
                    locator, roster, forces, catalog, null, intel, owner, null, null, battleState, snapshot,
                    new EnemyAiScheduler(battleState), new VisionService(roster, false, () => 0f), UnlimitedFocusFireSlots.Instance);
                Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
                EnemySquadronCaptureAssignments assignments = commander.Assignments.CaptureAssignments;
                tracked.Add(new FakeSquadron(1, owner.Id), new CommandedSquadron(Rated(ShipClass.Fighter, 1f, 1f), null));
                tracked.Add(new FakeSquadron(2, owner.Id), new CommandedSquadron(Rated(ShipClass.Fighter, 1f, 1f), null));

                // The near zone is already taken (own satellite, no target left); only the far zone has targets.
                assignments.AddTarget(far);
                commander.GroupPlanner.UpdateGroups();

                List<EnemyWingGroup> outer = commander.Assignments.OuterGroups;
                Assert.That(outer[0].HomeZone, Is.SameAs(zones.Zones[1]));
                Assert.That(outer[1].Zone, Is.SameAs(zones.Zones[0]));
                if (attacked)
                {
                    Assert.That(outer[0].Zone, Is.SameAs(zones.Zones[1]), "A held zone under attack is defended.");
                }
                else
                {
                    Assert.That(outer[0].Zone, Is.Null, "The far zone is worked by the other group: no sharing, raid.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(satelliteView); }
        }

        [Test]
        public void Allocation_ForceStalledBelowAnEvenFightIsReleasedAfterNinetySeconds()
        {
            var (planner, _, _, weak, _, _) = AllocationPlanner(defended: true);
            IShipEntity[] ships = { weak };
            planner.Reconcile(ships);
            // A force already sent to the defended zone: it keeps the zone until its stall is noticed.
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var force = (EnemyShipTaskGroup)typeof(EnemyShipTaskGroupPlanner).GetMethod("GetOrCreateZoneGroup", flags)
                .Invoke(planner, new object[] { "zone:0" });
            planner.Groups[0].Ships.Remove(weak);
            force.Ships.Add(weak);
            typeof(EnemyShipTaskGroupPlanner).GetMethod("RebuildGroups", flags).Invoke(planner, null);

            planner.Allocate(ships, new HashSet<string>(), stationPressure: false, now: 10f);
            planner.Reconcile(ships);
            planner.Allocate(ships, new HashSet<string>(), stationPressure: false, now: 60f);
            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.True, "A short stall keeps the attack.");

            planner.Reconcile(ships);
            planner.Allocate(ships, new HashSet<string>(),
                stationPressure: false, now: 10f + EnemySiegeWatch.STALLED_SIEGE_SECONDS);

            Assert.That(planner.Groups.Any(group => group.IsCaptureDetachment &&
                group.ContextBuilder.AssignedZoneId == "zone:0"), Is.False,
                "A force kept below an even fight takes nothing: it leaves the zone.");
        }

        [Test]
        public void ArmedStructures_SeenOnceStayDefendersOutOfSight()
        {
            GameObject satelliteView = new GameObject("Satellite");
            GameObject scoutView = new GameObject("Scout");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                var locator = new EntityLocator();
                locator.AddEntity(new FakeEntity(new FakeHealthModel(satelliteView.transform), TestPlayers.Human, 1)
                    { IsUnit = false, IsDefendPlatform = true });
                UnitCombatProfileCatalog catalog = PlatformCatalog();
                var snapshot = new AiWorldSnapshot(locator);
                var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
                var vision = new VisionService(roster, true, () => 0f);
                var intel = new HostileIntelModel();
                var unseen = new ForceComposition();
                EnemyStructureScan.AddArmedStructures(unseen, snapshot, roster, vision, forces, intel,
                    TestPlayers.Enemy, Vector3.zero, 500f);

                vision.Register(TestPlayers.Enemy, scoutView.transform, 200f);
                var seen = new ForceComposition();
                EnemyStructureScan.AddArmedStructures(seen, snapshot, roster, vision, forces, intel,
                    TestPlayers.Enemy, Vector3.zero, 500f);
                vision.Unregister(scoutView.transform);
                var remembered = new ForceComposition();
                EnemyStructureScan.AddArmedStructures(remembered, snapshot, roster, vision, forces, intel,
                    TestPlayers.Enemy, Vector3.zero, 500f);

                Assert.That(unseen.IsEmpty, Is.True, "A platform never seen is unknown.");
                Assert.That(seen.IsEmpty, Is.False);
                Assert.That(remembered.IsEmpty, Is.False, "Once seen, a platform that cannot move stays a defender.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(satelliteView);
                UnityEngine.Object.DestroyImmediate(scoutView);
            }
        }

        [Test]
        public void WingGroups_ZonelessGroupWithoutARaidWorksTheCenterTogether()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var locator = new EntityLocator();
            UnitCombatProfile fighter = Rated(ShipClass.Fighter, 100f, 10f);
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                .Add(UnitTypeId.Squadron(TestUnits.VULTURE), fighter);
            var snapshot = new AiWorldSnapshot(locator);
            var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
            // The outer zone is already the AI's; the center still has its relay to take.
            var zones = new ZoneSource(roster, 0, Vector3.zero, Vector3.right * 1500f);
            zones.Zones[1].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            var intel = new TeamIntelRegistry();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), zones, locator,
                roster, forces, catalog, new ScoutPlacement(), intel, owner, null, null, battleState, snapshot,
                new EnemyAiScheduler(battleState), new VisionService(roster, false, () => 0f), UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            // The center takes its first wings itself (CENTER_FIRST_WINGS); the next one joins the outer group.
            for (int i = 0; i < EnemyWingGroupPlanner.CENTER_FIRST_WINGS; i++)
            {
                var centerWing = new FakeSquadron(10 + i, owner.Id);
                locator.AddEntity(centerWing);
                tracked.Add(centerWing, new CommandedSquadron(fighter, null));
            }
            commander.GroupPlanner.UpdateGroups();
            var wing = new FakeSquadron(1, owner.Id);
            locator.AddEntity(wing);
            tracked.Add(wing, new CommandedSquadron(fighter, null));

            commander.GroupPlanner.CollectCaptureTargets();
            commander.GroupPlanner.UpdateGroups();
            commander.RaidPlanner.AssignRaiders();
            commander.GroupPlanner.AssignCaptureTargets();

            List<EnemyWingGroup> outer = commander.Assignments.OuterGroups;
            EnemySquadronCaptureAssignments assignments = commander.Assignments.CaptureAssignments;
            Assert.That(outer.Single().Members, Does.Contain(wing));
            Assert.That(outer.Single().Zone, Is.Null);
            Assert.That(assignments.TryGetTarget(wing, out Vector3 target), Is.True);
            Assert.That(target, Is.EqualTo(Vector3.zero), "Without a raid the wing joins the center, not a lone target.");
        }

        [Test]
        public void CaptureRoute_PassesAHostileCenterByAWaypoint()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var zones = new ZoneSource(roster, 0, Vector3.zero);
            zones.Zones[0].Restore(TestPlayers.Human, PlayerId.None, 0f, false);
            var builder = CreateContextBuilder(new ShipService(), null, Array.Empty<IEnemyCaptureObjectiveSource>(),
                new EntityLocator(), null, roster, null, new TeamIntelRegistry(), null,
                roster.Get(TestPlayers.Enemy), null, new TestHazards(), zones, null,
                new EnemyStationPressureTracker(), null);
            EnemyRouteSafety route = builder.RouteSafety;
            Vector3 origin = new Vector3(-2000f, 0f, 0f);
            Vector3 target = new Vector3(2000f, 0f, 100f);

            Vector3 waypoint = route.RouteAroundHostileCenter(origin, target);
            Vector3 inCenter = route.RouteAroundHostileCenter(origin, Vector3.right * 5f);
            zones.Zones[0].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            Vector3 ownCenter = route.RouteAroundHostileCenter(origin, target);

            Assert.That(waypoint, Is.Not.EqualTo(target));
            Assert.That(new Vector2(waypoint.x, waypoint.z).magnitude, Is.GreaterThan(2f * zones.Zones[0].Radius),
                "The waypoint lies outside the hostile center.");
            Assert.That(inCenter, Is.EqualTo(Vector3.right * 5f), "A target in the center is approached directly.");
            Assert.That(ownCenter, Is.EqualTo(target), "An own center is crossed directly.");
        }

        [Test]
        public void ArmedStructures_AreRatedByTheirPlatformTypesWeapons()
        {
            GameObject view = new GameObject("Satellite");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                var locator = new EntityLocator();
                var satellite = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 1)
                    { IsUnit = false, IsDefendPlatform = true };
                locator.AddEntity(satellite);
                UnitCombatProfileCatalog catalog = PlatformCatalog();
                var snapshot = new AiWorldSnapshot(locator);
                var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
                var vision = new VisionService(roster, false, () => 0f);
                var wing = new ForceComposition();
                wing.AddNew(Rated(ShipClass.Fighter, 100f, 10f), false);

                var turbolaser = new ForceComposition();
                satellite.Type = TestDefendPlatforms.TURBOLASER_SATELLITE;
                EnemyStructureScan.AddArmedStructures(turbolaser, snapshot, roster, vision, forces,
                    new HostileIntelModel(), TestPlayers.Enemy, Vector3.zero, 500f);
                var quadLaser = new ForceComposition();
                satellite.Type = TestDefendPlatforms.QUAD_LASER_SATELLITE;
                EnemyStructureScan.AddArmedStructures(quadLaser, snapshot, roster, vision, forces,
                    new HostileIntelModel(), TestPlayers.Enemy, Vector3.zero, 500f);

                Assert.That(CombatMatchup.Advantage(wing, turbolaser), Is.GreaterThan(CombatMatchup.Advantage(wing, quadLaser)),
                    "A wing fares better against the satellite whose guns hurt it less.");
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [TestCase(TestDefendPlatforms.TURBOLASER_SATELLITE, true)]
        [TestCase(TestDefendPlatforms.QUAD_LASER_SATELLITE, false)]
        public void SquadronRaid_BombersWithoutAMineHitTheSatelliteOfTheirZoneWhenTheyBeatIt(DefendPlatformType type,
            bool expectsRaid)
        {
            GameObject view = new GameObject("Satellite");
            try
            {
                Vector3 zoneCenter = Vector3.right * 500f;
                view.transform.position = zoneCenter;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                var satellite = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 10f }, TestPlayers.Human, 50)
                    { IsUnit = false, IsDefendPlatform = true, Type = type };
                locator.AddEntity(satellite);
                UnitCombatProfileCatalog catalog = PlatformCatalog();
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
                UnitCombatProfile bomber = Rated(ShipClass.Bomber, 100f, 10f);
                profiles.Add(UnitTypeId.Squadron(TestUnits.VULTURE), bomber);
                var snapshot = new AiWorldSnapshot(locator);
                var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
                var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
                var intel = new TeamIntelRegistry();
                var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(),
                    new ZoneSource(roster, -1, zoneCenter), locator, roster, forces, catalog, new ScoutPlacement(), intel,
                    owner, null, null, battleState, snapshot, new EnemyAiScheduler(battleState),
                    new VisionService(roster, false, () => 0f), UnlimitedFocusFireSlots.Instance);
                Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
                var wings = new[] { new FakeSquadron(1, owner.Id), new FakeSquadron(2, owner.Id) };
                foreach (FakeSquadron wing in wings)
                {
                    locator.AddEntity(wing);
                    tracked.Add(wing, new CommandedSquadron(bomber, null));
                }

                commander.GroupPlanner.CollectCaptureTargets();
                commander.GroupPlanner.UpdateGroups();
                commander.RaidPlanner.AssignRaiders();

                Dictionary<ISquadronFacade, HostileSighting> raids = commander.Assignments.Raids;
                if (expectsRaid)
                {
                    Assert.That(raids.Keys, Is.EquivalentTo(wings), "The bombers go together.");
                    Assert.That(raids.Values.Select(raid => raid.EntityId), Is.All.EqualTo(satellite.Id));
                }
                else
                {
                    Assert.That(raids, Is.Empty, "Bombers do not fly into guns that beat them.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // Zone macro (user 2026-12-07): bombers hit the anti-fighter satellite first, then other structures, then mines;
        // one fighter wing guards them and the other keeps capturing.
        [Test]
        public void ZoneMacro_BombersStrikeTheAntiFighterSatelliteFirst_OneFighterGuardsThem_TheOtherCaptures()
        {
            GameObject quadView = new GameObject("Quad laser");
            GameObject turbolaserView = new GameObject("Turbolaser");
            GameObject mineView = new GameObject("Mine");
            try
            {
                Vector3 zoneCenter = Vector3.right * 500f;
                quadView.transform.position = zoneCenter + Vector3.right * 3f;
                turbolaserView.transform.position = zoneCenter;
                mineView.transform.position = zoneCenter + Vector3.forward * 3f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                var quad = new FakeEntity(new FakeHealthModel(quadView.transform) { Hull = 10f }, TestPlayers.Human, 50)
                    { IsUnit = false, IsDefendPlatform = true, Type = TestDefendPlatforms.QUAD_LASER_SATELLITE };
                var turbolaser = new FakeEntity(new FakeHealthModel(turbolaserView.transform) { Hull = 10f },
                    TestPlayers.Human, 51) { IsUnit = false, IsDefendPlatform = true, Type = TestDefendPlatforms.TURBOLASER_SATELLITE };
                var mine = new FakeEntity(new FakeHealthModel(mineView.transform), TestPlayers.Human, 52)
                    { IsMine = true, IsUnit = false };
                locator.AddEntity(quad);
                locator.AddEntity(turbolaser);
                locator.AddEntity(mine);
                UnitCombatProfileCatalog catalog = PlatformCatalog();
                // The raid force rates each wing by its type (FakeSquadron reports a Vulture).
                ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                    .Add(UnitTypeId.Squadron(TestUnits.VULTURE), Rated(ShipClass.Fighter, 1000f, 100f));
                var snapshot = new AiWorldSnapshot(locator);
                var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
                var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
                var intel = new TeamIntelRegistry();
                intel.Get(owner.Team).ReportMine(new HostileSighting(mine.Id, default, mine.Owner,
                    new FormationPoint(mineView.transform.position.x, mineView.transform.position.z), 100f, 0f, 1f,
                    BattleClock.CurrentElapsed));
                var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(),
                    new ZoneSource(roster, -1, zoneCenter), locator, roster, forces, catalog, new ScoutPlacement(), intel,
                    owner, null, null, battleState, snapshot, new EnemyAiScheduler(battleState),
                    new VisionService(roster, false, () => 0f), UnlimitedFocusFireSlots.Instance);
                commander.SetOuterWingCount(2);
                Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
                var bomber = new FakeSquadron(1, owner.Id);
                var fighters = new[] { new FakeSquadron(2, owner.Id), new FakeSquadron(3, owner.Id) };
                // The wings stand at full strength: the raid force rates each by its current hull.
                foreach (FakeSquadron wing in fighters.Append(bomber))
                {
                    ((FakeHealthModel)wing.Status).Hull = 1000f;
                }
                locator.AddEntity(bomber);
                tracked.Add(bomber, new CommandedSquadron(Rated(ShipClass.Bomber, 1000f, 100f), null));
                foreach (FakeSquadron fighter in fighters)
                {
                    locator.AddEntity(fighter);
                    tracked.Add(fighter, new CommandedSquadron(Rated(ShipClass.Fighter, 1000f, 100f), null));
                }

                commander.GroupPlanner.CollectCaptureTargets();
                commander.GroupPlanner.UpdateGroups();
                commander.RaidPlanner.AssignRaiders();
                commander.GroupPlanner.AssignCaptureTargets();

                EnemyWingAssignments assignments = commander.Assignments;
                Assert.That(assignments.OuterGroups.Single().Members, Is.EquivalentTo(fighters.Append(bomber)));
                Assert.That(assignments.Raids.Keys, Is.EquivalentTo(new[] { bomber }), "Only the bomber strikes.");
                Assert.That(assignments.Raids[bomber].EntityId, Is.EqualTo(quad.Id),
                    "The satellite hurting fighters most comes before the other satellite and the mine.");
                Assert.That(assignments.BomberEscorts.Count, Is.EqualTo(1), "One fighter wing per bomber wing.");
                ISquadronFacade escort = assignments.BomberEscorts.Keys.Single();
                Assert.That(assignments.BomberEscorts[escort], Is.SameAs(bomber));
                ISquadronFacade capturer = fighters.Single(fighter => fighter != escort);
                Assert.That(assignments.CaptureAssignments.TryGetTarget(capturer, out _), Is.True,
                    "The other fighter keeps taking the zone.");
                Assert.That(assignments.CaptureAssignments.TryGetTarget(escort, out _), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(quadView);
                UnityEngine.Object.DestroyImmediate(turbolaserView);
                UnityEngine.Object.DestroyImmediate(mineView);
            }
        }

        // Zone macro: wings capture the zone first, then hunt hostile squadrons there, those attacking own wings first
        // (battle 20261207_152659 follow-up: "capture mining sites and satellites first, then engage").
        [Test]
        public void ZoneMacro_WingsCaptureFirst_ThenHuntTheSquadronAttackingOwnWingsFirst()
        {
            Vector3 zoneCenter = Vector3.zero;
            PlayerRoster roster = TestPlayers.CreateDuel();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var locator = new EntityLocator();
            var ownWing = new FakeEntity(new FakeHealthModel(null) { ShipClass = ShipClass.Fighter }, TestPlayers.Enemy, 70);
            var nearHostile = new FakeEntity(new FakeHealthModel(null) { ShipClass = ShipClass.Fighter }, TestPlayers.Human, 60);
            var attacker = new FakeEntity(new FakeHealthModel(null) { ShipClass = ShipClass.Fighter }, TestPlayers.Human, 61)
                { Target = ownWing };
            locator.AddEntity(ownWing);
            locator.AddEntity(nearHostile);
            locator.AddEntity(attacker);
            var intel = new TeamIntelRegistry();
            intel.Get(owner.Team).Report(new HostileSighting(nearHostile.Id, UnitTypeId.Squadron(TestUnits.VULTURE),
                TestPlayers.Human, new FormationPoint(zoneCenter.x, zoneCenter.z), 100f, 0f, 1f, BattleClock.CurrentElapsed));
            intel.Get(owner.Team).Report(new HostileSighting(attacker.Id, UnitTypeId.Squadron(TestUnits.VULTURE),
                TestPlayers.Human, new FormationPoint(zoneCenter.x + 3f, zoneCenter.z), 100f, 0f, 1f,
                BattleClock.CurrentElapsed));
            UnitCombatProfileCatalog catalog = PlatformCatalog();
            // The hostile wings are rated as defenders of the zone's site.
            ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                .Add(UnitTypeId.Squadron(TestUnits.VULTURE), Rated(ShipClass.Fighter, 1f, 1f));
            var snapshot = new AiWorldSnapshot(locator);
            var forces = new ForceCompositionBuilder(locator, catalog, snapshot);
            var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
            // The center is the only zone: every wing works it as group A.
            var zones = new ZoneSource(roster, 0, zoneCenter);
            var commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(),
                zones, locator, roster, forces, catalog, new ScoutPlacement(scouts: false), intel,
                owner, null, null, battleState, snapshot, new EnemyAiScheduler(battleState),
                new VisionService(roster, false, () => 0f), UnlimitedFocusFireSlots.Instance);
            Dictionary<ISquadronFacade, CommandedSquadron> tracked = commander.Assignments.Squadrons;
            var interceptor = new FakeSquadron(1, owner.Id);
            var fighter = new FakeSquadron(2, owner.Id);
            locator.AddEntity(interceptor);
            locator.AddEntity(fighter);
            tracked.Add(interceptor, new CommandedSquadron(Rated(ShipClass.Interceptor, 1000f, 100f), null));
            tracked.Add(fighter, new CommandedSquadron(Rated(ShipClass.Fighter, 1000f, 100f), null));
            EnemyWingAssignments assignments = commander.Assignments;
            void Decide()
            {
                commander.GroupPlanner.CollectCaptureTargets();
                commander.GroupPlanner.UpdateGroups();
                commander.RaidPlanner.AssignRaiders();
                commander.GroupPlanner.AssignCaptureTargets();
            }

            Decide();
            Assert.That(assignments.CenterGroup.Members, Is.EquivalentTo(new[] { interceptor, fighter }));
            Assert.That(assignments.Hunts, Is.Empty, "While the center has a site to take, nobody hunts.");
            Assert.That(assignments.CaptureAssignments.TryGetTarget(interceptor, out _), Is.True);
            Assert.That(assignments.CaptureAssignments.TryGetTarget(fighter, out _), Is.True);

            zones.Zones[0].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            Decide();
            Assert.That(assignments.Hunts.Keys, Is.EquivalentTo(new[] { interceptor, fighter }),
                "Once the zone is taken, interceptors and fighters engage.");
            Assert.That(assignments.Hunts.Values.Select(prey => prey.EntityId), Is.All.EqualTo(attacker.Id),
                "The squadron attacking own wings comes before the nearer one.");
        }

        [TestCase(ShipClass.Bomber, true, 0, 0, false, true, EnemyWingZoneJob.Strike)]
        [TestCase(ShipClass.Bomber, false, 0, 0, true, true, EnemyWingZoneJob.BomberHold)]
        [TestCase(ShipClass.Interceptor, false, 0, 0, true, false, EnemyWingZoneJob.HuntSquadrons)]
        [TestCase(ShipClass.Interceptor, false, 0, 0, true, true, EnemyWingZoneJob.Capture)]
        [TestCase(ShipClass.Interceptor, true, 0, 1, true, false, EnemyWingZoneJob.HuntSquadrons)]
        [TestCase(ShipClass.Interceptor, false, 0, 0, false, true, EnemyWingZoneJob.Capture)]
        [TestCase(ShipClass.Fighter, true, 0, 1, true, true, EnemyWingZoneJob.EscortBombers)]
        [TestCase(ShipClass.Fighter, true, 1, 1, false, true, EnemyWingZoneJob.Capture)]
        [TestCase(ShipClass.Fighter, false, 0, 0, true, true, EnemyWingZoneJob.Capture)]
        [TestCase(ShipClass.Fighter, false, 0, 0, true, false, EnemyWingZoneJob.HuntSquadrons)]
        public void ZoneMacro_PicksOneJobPerWing(ShipClass wingClass, bool bombersStrike, int escortsGiven,
            int escortsWanted, bool hostileSquadrons, bool captureLeft, EnemyWingZoneJob expected)
        {
            Assert.That(EnemyWingZoneMacro.PickJob(wingClass, bombersStrike, escortsGiven, escortsWanted,
                hostileSquadrons, captureLeft), Is.EqualTo(expected));
        }

        [Test]
        public void ZoneMacro_EscortsAndTargetOrder()
        {
            Assert.That(EnemyWingZoneMacro.EscortsWanted(0, true), Is.Zero);
            Assert.That(EnemyWingZoneMacro.EscortsWanted(2, true), Is.EqualTo(2), "In a zone one escort per bomber.");
            Assert.That(EnemyWingZoneMacro.EscortsWanted(1, false), Is.EqualTo(int.MaxValue),
                "A raid outside any zone takes every fighter along.");
            Assert.That(EnemyWingZoneMacro.CompareStrikeTargets(true, 0f, 1f, false, 0f, 100f), Is.Positive,
                "A structure comes before a nearer mine.");
            Assert.That(EnemyWingZoneMacro.CompareStrikeTargets(false, 50f, 100f, false, 5f, 1f), Is.Negative,
                "More damage to fighters first, whatever the distance.");
            Assert.That(EnemyWingZoneMacro.CompareHuntTargets(true, 100f, false, 1f), Is.Negative);
        }

        [Test]
        public void SiteObjectives_HostileSatelliteBlocksItsPad()
        {
            GameObject view = new GameObject("Satellite");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                var locator = new EntityLocator();
                var satellite = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 7)
                    { IsUnit = false, IsDefendPlatform = true };
                locator.AddEntity(satellite);
                var site = new CaptureSiteStub(Vector3.zero)
                    { Kind = CaptureSiteKind.Satellite, Owner = TestPlayers.Human, FacilityState = CaptureSiteState.Operational };
                // A second pad of the same point: a pad alone at its point is a free lane pad, never a ship objective.
                var partner = new CaptureSiteStub(Vector3.right * 200f)
                    { Kind = CaptureSiteKind.Satellite, Owner = TestPlayers.Enemy, FacilityState = CaptureSiteState.Operational };
                var sites = new SiteSource(site, partner);
                CaptureSiteData data = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                    "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
                var vision = new VisionService(roster, false, () => 0f);
                var source = new EnemySiteObjectives(sites, sites, data, roster, roster.Get(TestPlayers.Enemy),
                    new AiWorldSnapshot(locator), vision, LoadDockSettings(), new EnemyFactionModel(null, null));
                var objectives = new List<EnemyCaptureObjective>();

                source.AddStrategicObjectives(objectives, new HostileIntelModel());

                EnemyCaptureObjective objective = objectives.Single();
                Assert.That(objective.BlockingFacilityId, Is.EqualTo(satellite.Id));
                Assert.That(objective.IsMine, Is.False, "Ships rank a blocking non-mine facility before the relay.");
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // W22: a free lane pad (the only site of its point) is work for wings, never a ship-force objective.
        [Test]
        public void SiteObjectives_FreePadIsNoShipObjectiveButAWingTarget()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var sites = new SiteSource(new CaptureSiteStub(Vector3.zero) { Kind = CaptureSiteKind.Satellite, PointId = 9 });
            CaptureSiteData data = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
            var source = new EnemySiteObjectives(sites, sites, data, roster, roster.Get(TestPlayers.Enemy),
                new AiWorldSnapshot(new EntityLocator()), new VisionService(roster, false, () => 0f), LoadDockSettings(),
                new EnemyFactionModel(null, null));
            var objectives = new List<EnemyCaptureObjective>();
            var assignments = new EnemySquadronCaptureAssignments();

            source.AddStrategicObjectives(objectives, new HostileIntelModel());
            source.AddSquadronTargets(assignments, new HostileIntelModel());

            Assert.That(objectives, Is.Empty);
            Assert.That(assignments.HasTargets, Is.True);
        }

        // Merchant Space Dock: a capture target with its own bonus while the team does not hold it, higher while a fleet
        // job needs a ship only the dock sells.
        [TestCase(false)]
        [TestCase(true)]
        public void DockObjective_NeutralOrHostile_GetsTheBonus_HigherWhileNeeded(bool hostile)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EnemyDockSettings settings = LoadDockSettings();
            Assert.That(settings.PriorityBonus, Is.GreaterThan(0f));
            Assert.That(settings.NeededPriorityBonus, Is.GreaterThan(settings.PriorityBonus));
            var site = new CaptureSiteStub(Vector3.zero)
                { Kind = CaptureSiteKind.Dock, Owner = hostile ? TestPlayers.Human : PlayerId.None };
            var economy = new EnemyFactionModel(null, null);
            IEnemyCaptureObjectiveSource source = SiteObjectives(new SiteSource(site), roster, economy)[0];
            new BattleClock(null);

            Assert.That(DockBonus(source), Is.EqualTo(settings.PriorityBonus));
            economy.IsDockNeeded = true;
            Assert.That(DockBonus(source), Is.EqualTo(settings.NeededPriorityBonus));
        }

        // Rule 8: a need that flickers every cycle changes the bonus once; it falls back only after the whole hold.
        [Test]
        public void DockObjective_HigherBonus_IsHeldAfterTheNeedEnds()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EnemyDockSettings settings = LoadDockSettings();
            float hold = settings.NeededHoldSeconds;
            Assert.That(hold, Is.GreaterThan(0f));
            var economy = new EnemyFactionModel(null, null) { IsDockNeeded = true };
            IEnemyCaptureObjectiveSource source = SiteObjectives(
                new SiteSource(new CaptureSiteStub(Vector3.zero) { Kind = CaptureSiteKind.Dock }), roster, economy)[0];
            var clock = new BattleClock(null);
            try
            {
                const int CYCLES = 8;
                float lastNeed = 0f;
                for (int i = 0; i < CYCLES; i++)
                {
                    float now = i * hold / CYCLES;
                    clock.Restore(now);
                    economy.IsDockNeeded = i % 2 == 0;
                    lastNeed = economy.IsDockNeeded ? now : lastNeed;
                    Assert.That(DockBonus(source), Is.EqualTo(settings.NeededPriorityBonus), $"cycle {i}");
                }

                clock.Restore(lastNeed + hold * 0.99f);
                Assert.That(DockBonus(source), Is.EqualTo(settings.NeededPriorityBonus));
                clock.Restore(lastNeed + hold * 1.01f);
                Assert.That(DockBonus(source), Is.EqualTo(settings.PriorityBonus));
            }
            finally
            {
                clock.Restore(0f);
            }
        }

        // The own dock is offered only for its defense, without a bonus; an ally's dock is no target at all.
        [Test]
        public void DockObjective_OwnOrAlliedDock_GetsNoBonus()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            var site = new CaptureSiteStub(Vector3.zero) { Kind = CaptureSiteKind.Dock, Owner = TestPlayers.Enemy };
            var economy = new EnemyFactionModel(null, null) { IsDockNeeded = true };
            IEnemyCaptureObjectiveSource source = SiteObjectives(new SiteSource(site), roster, economy)[0];
            var objectives = new List<EnemyCaptureObjective>();

            source.AddStrategicObjectives(objectives, new HostileIntelModel());
            Assert.That(objectives, Is.Empty, "A quiet own dock is no objective.");

            var intel = new HostileIntelModel();
            intel.Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                default, 100f, 0f, 1f, BattleClock.CurrentElapsed));
            source.AddStrategicObjectives(objectives, intel);
            Assert.That(objectives.Single().IsThreatened, Is.True);
            Assert.That(objectives.Single().PriorityBonus, Is.Zero);

            objectives.Clear();
            site.Owner = TestPlayers.SecondEnemy;
            source.AddStrategicObjectives(objectives, intel);
            Assert.That(objectives, Is.Empty, "The ally's dock.");
        }

        private static float DockBonus(IEnemyCaptureObjectiveSource source)
        {
            var objectives = new List<EnemyCaptureObjective>();
            source.AddStrategicObjectives(objectives, new HostileIntelModel());
            return objectives.Single().PriorityBonus;
        }

        // Turbolaser satellites barely hurt strikecraft; quad laser satellites shred them.
        private static UnitCombatProfileCatalog PlatformCatalog()
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var platforms = (Dictionary<DefendPlatformType, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_platformProfiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            platforms.Add(TestDefendPlatforms.TURBOLASER_SATELLITE, Rated(ShipClass.Structure, 10f, 0.1f));
            platforms.Add(TestDefendPlatforms.QUAD_LASER_SATELLITE, Rated(ShipClass.Structure, 10f, 100f));
            return catalog;
        }

        private static UnitCombatProfile Rated(ShipClass shipClass, float hull, float dps)
        {
            float[] rates = Enumerable.Repeat(dps, ForceComposition.ClassSlots).ToArray();
            return new UnitCombatProfile(shipClass, hull, 0f, rates, rates, new float[ForceComposition.ClassSlots],
                Array.Empty<UnitCombatProfile>());
        }

        private sealed class ScoutPlacement : IEnemyStructurePlacementService
        {
            private readonly bool _scouts;
            public ScoutPlacement(bool scouts = true) => _scouts = scouts;
            public bool IsRecovering => false;
            public bool TryGetPosition(out Vector3 position) { position = default; return false; }
            public bool TryGetScoutTarget(out Vector3 position) { position = Vector3.left * 100f; return _scouts; }
            public void RecordPlacement(string request, Vector3 position) { }
            public void RecordDeferred(string request, float refund) { }
            public void RecordStationBuilt(Vector3 position) { }
            public void RecordDestroyedPosition(Vector3 position) { }
            public void Reset() { }
        }

        private sealed class FakeSquadron : IEntity, ISquadronFacade, IUnitTypeFacade, IUnitOrderObserverFacade
        {
            public IEntity AttackTarget => null;
            public event Action Released;
            public UnitOrderType CurrentOrder { get; set; }
            public int OrdersReceived { get; private set; }
            public int ReleaseListeners => Released == null ? 0 : Released.GetInvocationList().Length;
            public long Id { get; }
            public long EntityId => Id;
            public PlayerId Owner { get; }
            public IEntityStatus Status { get; } = new FakeHealthModel(null);
            public UnitTypeId UnitTypeId => UnitTypeId.Squadron(TestUnits.VULTURE);
            public Vector3 WorldPosition => Vector3.zero;
            public bool IsEngaging => false;
            public float IdleLeashRadius => 0f;
            public FakeSquadron(long id, PlayerId owner) { Id = id; Owner = owner; }
            public void Guard(IEntity friendly, Vector3 offset) => OrdersReceived++;
            public void AttackMoveTo(Vector3 position) => OrdersReceived++;
            public void Hunt() => OrdersReceived++;
            public void Release() => Released();
            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade => EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade) ? healthFacade :
                (TFacade)(object)this;
            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade))
                {
                    return true;
                }

                if (this is TFacade found) { facade = found; return true; }
                facade = default;
                return false;
            }
        }

        [Test]
        public void IntelGatherer_DoesNotReportCloakedShipInVisibleTerrain()
        {
            GameObject view = new GameObject("Cloaked target");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                EntityLocator locator = new EntityLocator();
                FakeEntity target = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 1);
                target.Modifiers.SetCloaked(true);
                locator.AddEntity(target);
                TeamIntelRegistry registry = new TeamIntelRegistry();
                VisionService vision = new VisionService(roster, false, () => 0f);
                AiWorldSnapshot snapshot = new AiWorldSnapshot(locator);
                TeamHostileIntelService gatherer = new TeamHostileIntelService(
                    locator, vision, roster, registry, snapshot);
                snapshot.Initialize();
                gatherer.Initialize();
                try
                {
                    gatherer.RegisterPlayer(owner);
                    gatherer.GatherAll(BattleClock.CurrentElapsed);
                    Assert.That(registry.Get(owner.Team).Sightings, Is.Empty);

                    float lastSeen = BattleClock.CurrentElapsed - 5f;
                    registry.Get(owner.Team).Report(new HostileSighting(target.Id,
                        UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                        new FormationPoint(100f, 0f), 1f, 0f, 1f, lastSeen));
                    gatherer.GatherAll(BattleClock.CurrentElapsed);
                    Assert.That(registry.Get(owner.Team).Sightings.Single().SeenAt, Is.EqualTo(lastSeen));
                    Assert.That(registry.Get(owner.Team).Sightings.Single().Position.X, Is.EqualTo(100f));

                    target.Modifiers.SetCloaked(false);
                    gatherer.GatherAll(BattleClock.CurrentElapsed);
                    Assert.That(registry.Get(owner.Team).Sightings.Count, Is.EqualTo(1));
                    Assert.That(registry.Get(owner.Team).Sightings.Single().Position.X, Is.Zero);
                }
                finally
                {
                    gatherer.LateDispose();
                    snapshot.LateDispose();
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [TestCase("FindLocalThreat")]
        [TestCase("FindClosestKnownShip")]
        public void StrategicTarget_CloakedContactDoesNotHideValidAlternative(string selector)
        {
            GameObject view = new GameObject("Targets");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                EntityLocator locator = new EntityLocator();
                FakeEntity first = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 1);
                FakeEntity second = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 2);
                locator.AddEntity(first);
                locator.AddEntity(second);
                TeamIntelRegistry registry = new TeamIntelRegistry();
                HostileIntelModel intel = registry.Get(owner.Team);
                intel.Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                    new FormationPoint(10f, 0f), 1f, 0f, 1f, 0f));
                intel.Report(new HostileSighting(2, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                    new FormationPoint(20f, 0f), 1f, 0f, 1f, 0f));
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null, registry,
                    new VisionService(roster, false, () => 0f), owner, null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod(selector,
                    BindingFlags.Instance | BindingFlags.NonPublic);
                object[] args = { Vector3.zero, 0f };
                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(first));
                // Build stores this result between decisions. Exercise the same cached-target path.
                builder.Targets.LocalThreat = first;

                first.Modifiers.SetCloaked(true);
                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(second));
                second.Modifiers.SetCloaked(true);
                Assert.That(find.Invoke(builder.Targets, args), Is.Null);
                first.Modifiers.SetCloaked(false);
                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(first));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [TestCase("FindLocalThreat", "removed")]
        [TestCase("FindLocalThreat", "destroyed")]
        [TestCase("FindLocalThreat", "replaced")]
        [TestCase("FindClosestKnownShip", "removed")]
        [TestCase("FindClosestKnownShip", "destroyed")]
        [TestCase("FindClosestKnownShip", "replaced")]
        public void StrategicTarget_InvalidCachedEntityIsNotRetained(string selector, string change)
        {
            GameObject view = new GameObject("Targets");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                EntityLocator locator = new EntityLocator();
                FakeEntity first = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 1);
                FakeEntity second = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 2);
                locator.AddEntity(first);
                locator.AddEntity(second);
                TeamIntelRegistry registry = new TeamIntelRegistry();
                HostileIntelModel intel = registry.Get(owner.Team);
                intel.Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                    new FormationPoint(10f, 0f), 1f, 0f, 1f, 0f));
                intel.Report(new HostileSighting(2, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                    new FormationPoint(20f, 0f), 1f, 0f, 1f, 0f));
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null, registry,
                    new VisionService(roster, false, () => 0f), owner, null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod(selector,
                    BindingFlags.Instance | BindingFlags.NonPublic);
                object[] args = { Vector3.zero, 0f };
                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(first));
                // Build stores this result between decisions. Exercise the same cached-target path.
                builder.Targets.LocalThreat = first;

                builder.Targets.FleetTarget = first;
                if (change == "destroyed")
                {
                    ((FakeHealthModel)first.Status).IsDestroyed = true;
                }
                else
                {
                    locator.RemoveEntity(first);
                }

                if (change == "replaced")
                {
                    FakeEntity replacement = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 1);
                    locator.AddEntity(replacement);
                    Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(replacement));
                }
                else
                {
                    Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(second));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }


        // P1 (2026-12-05): hunt and raid targets go through EnemyTargetCommitment. A valid target stays at least
        // MIN_TARGET_SECONDS, then yields only to one past SWITCH_MARGIN (squared distance); an invalid one at once.
        [TestCase("FindClosestKnownShip")]
        [TestCase("FindRaidTarget")]
        public void StrategicTarget_ValidTargetIsCommittedForMinimumTimeAndMargin(string selector)
        {
            GameObject firstView = new GameObject("First");
            GameObject secondView = new GameObject("Second");
            try
            {
                bool hunt = selector == "FindClosestKnownShip";
                firstView.transform.position = Vector3.right * 10f;
                secondView.transform.position = Vector3.left * 12f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                EntityLocator locator = new EntityLocator();
                FakeEntity first = new FakeEntity(new FakeHealthModel(firstView.transform), TestPlayers.Human, 1)
                    { IsUnit = hunt };
                FakeEntity second = new FakeEntity(new FakeHealthModel(secondView.transform), TestPlayers.Human, 2)
                    { IsUnit = hunt };
                locator.AddEntity(first);
                locator.AddEntity(second);
                TeamIntelRegistry registry = new TeamIntelRegistry();
                if (hunt)
                {
                    HostileIntelModel intel = registry.Get(owner.Team);
                    intel.Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                        new FormationPoint(10f, 0f), 1f, 0f, 1f, 0f));
                    intel.Report(new HostileSighting(2, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                        new FormationPoint(-12f, 0f), 1f, 0f, 1f, 0f));
                }
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null, registry,
                    new VisionService(roster, false, () => 0f), owner, null, new TestHazards(), null, null,
                    new EnemyStationPressureTracker(), CreateRecovery(roster));
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod(selector,
                    BindingFlags.Instance | BindingFlags.NonPublic);
                object Pick(float originX, float now)
                {
                    object picked = find.Invoke(builder.Targets, new object[] { Vector3.right * originX, now });
                    // Build stores this result between decisions.
                    builder.Targets.FleetTarget = (IEntity)picked;
                    builder.Targets.RaidTarget = (IEntity)picked;
                    return picked;
                }
                float hold = EnemyTargetCommitment.MIN_TARGET_SECONDS;

                Assert.That(Pick(0f, 0f), Is.SameAs(first));
                // From x = -3 the second target is far more than the margin nearer (81 vs 169).
                Assert.That(Pick(-3f, hold * 0.5f), Is.SameAs(first), "Kept for the minimum time.");
                // From x = -1.2 the second target is nearer, but inside the margin (116.6 vs 125.4).
                Assert.That(Pick(-1.2f, hold * 2f), Is.SameAs(first), "Kept inside the switch margin.");
                Assert.That(Pick(-3f, hold * 2f), Is.SameAs(second), "Replaced past the margin after the hold.");

                ((FakeHealthModel)second.Status).IsDestroyed = true;
                Assert.That(Pick(-3f, hold * 2f + 1f), Is.SameAs(first), "An invalid target is replaced at once.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(firstView);
                UnityEngine.Object.DestroyImmediate(secondView);
            }
        }

// P1 (battle 132426: raid targets held 3.1 s median, 101 switches `defended`).
        [Test]
        public void RaidDefense_AKeptTargetIsDefendedOnlyPastTheSwitchMargin()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            float[] damage = Enumerable.Repeat(10f, ForceComposition.ClassSlots).ToArray();
            var profile = new UnitCombatProfile(ShipClass.Capital, 100f, 0f,
                damage, damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                .Add(UnitTypeId.Ship(TestUnits.VENATOR), profile);
            var registry = new TeamIntelRegistry();
            registry.Get(owner.Team).Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR),
                TestPlayers.Human, new FormationPoint(100f, 0f), 100f, 0f, 1f, 0f));
            var builder = CreateContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), new EntityLocator(),
                null, roster, catalog, registry, new VisionService(roster, false, () => 0f),
                owner, null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
            var threat = new ForceComposition();
            threat.Add(profile, 100f, 0f, 1f);
            float required = EnemyAiDifficultyProfile.Get(owner.Difficulty).RequiredAttackRatio;
            float target = required * (1f - EnemyTargetCommitment.SWITCH_MARGIN * 0.5f);
            // Own hull for an advantage halfway inside the margin (advantage grows with own hull).
            float low = 1f, high = 10000f;
            var own = new ForceComposition();
            for (int step = 0; step < 40; step++)
            {
                float middle = 0.5f * (low + high);
                own.Clear();
                own.Add(profile, middle, 0f, 1f);
                if (CombatMatchup.Advantage(own, threat) < target)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }
            builder.Group.OwnForce.Clear();
            builder.Group.OwnForce.Add(profile, high, 0f, 1f);

            Assert.That(builder.RouteSafety.IsDefended(0L, Vector3.zero, 0f), Is.True, "A new target is defended.");
            Assert.That(builder.RouteSafety.IsDefended(0L, Vector3.zero, 0f, kept: true), Is.False,
                "The picked target is kept inside the margin.");
        }

        [TestCase(0, 100f, true)]
        [TestCase(3, 100f, false)]
        [TestCase(0, 2000f, false)]
        public void RaidDefense_UsesLocalCombatStrengthInsteadOfAnyShipPresence(
            int ownShipCount, float defenderDistance, bool expectedDefended)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            EntityLocator locator = new EntityLocator();
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            float[] damage = Enumerable.Repeat(10f, ForceComposition.ClassSlots).ToArray();
            var profile = new UnitCombatProfile(ShipClass.Capital, 100f, 0f,
                damage, damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            profiles.Add(UnitTypeId.Ship(TestUnits.VENATOR), profile);
            var registry = new TeamIntelRegistry();
            registry.Get(owner.Team).Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR),
                TestPlayers.Human, new FormationPoint(defenderDistance, 0f), 100f, 0f, 1f, 0f));
            var builder = CreateContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster,
                catalog, registry, new VisionService(roster, false, () => 0f),
                owner, null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
            ForceComposition ownForce = builder.Group.OwnForce;
            for (int i = 0; i < ownShipCount; i++)
            {
                ownForce.AddNew(profile, false);
            }

            // Entity id 0 has no cached structure threat, so the defenders are read from intel at the position.
            Assert.That(builder.RouteSafety.IsDefended(0L, Vector3.zero, 0f), Is.EqualTo(expectedDefended));
        }

        // Hostiles on the way no longer block a raid (the encounter is a local fight or a pull-back);
        // a visible armed hostile structure covering the target does.
        [TestCase(0f, false, true)]
        [TestCase(3000f, false, true)]
        [TestCase(3000f, true, false)]
        public void RaidSelection_RouteForceNoLongerBlocksButAStaticDefenseDoes(float hostileZ, bool guardedByStructure,
            bool expectedRaid)
        {
            GameObject mineView = new GameObject("Mine");
            GameObject turretView = new GameObject("Satellite");
            try
            {
                mineView.transform.position = Vector3.right * 3000f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                EntityLocator locator = new EntityLocator();
                var mine = new FakeEntity(new FakeHealthModel(mineView.transform), TestPlayers.Human, 2)
                    { IsUnit = false, IsMine = true };
                locator.AddEntity(mine);
                if (guardedByStructure)
                {
                    turretView.transform.position = Vector3.right * 3200f;
                    locator.AddEntity(new FakeEntity(new FakeHealthModel(turretView.transform), TestPlayers.Human, 3)
                        { IsUnit = false, IsDefendPlatform = true });
                }
                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                float[] damage = Enumerable.Repeat(10f, ForceComposition.ClassSlots).ToArray();
                var profile = new UnitCombatProfile(ShipClass.Capital, 100f, 0f,
                    damage, damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
                profiles.Add(UnitTypeId.Ship(TestUnits.VENATOR), profile);
                ((Dictionary<DefendPlatformType, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_platformProfiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                    .Add(TestDefendPlatforms.TURBOLASER_SATELLITE, profile);
                var registry = new TeamIntelRegistry();
                // Three hostiles midway: beyond the target's defense radius, on or off the raid route.
                for (int i = 0; i < 3; i++)
                {
                    registry.Get(owner.Team).Report(new HostileSighting(10 + i, UnitTypeId.Ship(TestUnits.VENATOR),
                        TestPlayers.Human, new FormationPoint(1500f, hostileZ), 100f, 0f, 1f, 0f));
                }

                var builder = CreateContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster,
                    catalog, registry, new VisionService(roster, false, () => 0f),
                    owner, null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                builder.Group.LocalOwnForce.AddNew(profile, false);
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod("FindRaidTarget", flags);

                object raid = find.Invoke(builder.Targets, new object[] { Vector3.zero, 0f });

                Assert.That(raid, expectedRaid ? Is.SameAs(mine) : Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mineView);
                UnityEngine.Object.DestroyImmediate(turretView);
            }
        }

[TestCase(false)]
        [TestCase(true)]
        public void RaidSelection_ExposedMineOutranksCloserStructureAndCachedRaid(bool cacheStructure)
        {
            GameObject structureView = new GameObject("Structure");
            GameObject mineView = new GameObject("Mine");
            try
            {
                structureView.transform.position = Vector3.right * 5f;
                mineView.transform.position = Vector3.right * 20f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                EntityLocator locator = new EntityLocator();
                var structure = new FakeEntity(new FakeHealthModel(structureView.transform), TestPlayers.Human, 1)
                    { IsUnit = false };
                var mine = new FakeEntity(new FakeHealthModel(mineView.transform), TestPlayers.Human, 2)
                    { IsUnit = false, IsMine = true };
                locator.AddEntity(structure);
                var builder = CreateContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster,
                    null, new TeamIntelRegistry(), new VisionService(roster, false, () => 0f),
                    roster.Get(TestPlayers.Enemy), null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod("FindRaidTarget", flags);
                object[] args = { Vector3.zero, 0f };
                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(structure));
                if (cacheStructure)
                {
                    builder.Targets.RaidTarget = structure;
                }

                locator.AddEntity(mine);

                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(mine));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(structureView);
                UnityEngine.Object.DestroyImmediate(mineView);
            }
        }

        [TestCase(true, true, false)]
        [TestCase(false, false, false)]
        [TestCase(true, false, true)]
        [TestCase(false, false, true)]
        public void RaidSelection_HiddenMinesRequireHostileTeamIntel(bool allied, bool visible, bool remembered)
        {
            GameObject structureView = new GameObject("Structure");
            GameObject mineView = new GameObject("Mine");
            GameObject scoutView = new GameObject("Scout");
            try
            {
                structureView.transform.position = Vector3.right * 5f;
                mineView.transform.position = Vector3.right * 100f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                EntityLocator locator = new EntityLocator();
                var structure = new FakeEntity(new FakeHealthModel(structureView.transform), TestPlayers.Human, 1)
                    { IsUnit = false };
                var mine = new FakeEntity(new FakeHealthModel(mineView.transform),
                    allied ? TestPlayers.Enemy : TestPlayers.Human, 2) { IsUnit = false, IsMine = true };
                locator.AddEntity(mine);
                locator.AddEntity(structure);
                var vision = new VisionService(roster, true, () => 0f);
                vision.Register(TestPlayers.Enemy, scoutView.transform, visible ? 200f : 20f);
                var intel = new TeamIntelRegistry();
                if (remembered)
                {
                    intel.Get(roster.Get(TestPlayers.Enemy).Team).ReportMine(new HostileSighting(
                        mine.Id, default, mine.Owner, new FormationPoint(100f, 0f), 100f, 0f, 1f, 0f));
                }

                var builder = CreateContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster,
                    null, intel, vision, roster.Get(TestPlayers.Enemy),
                    null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                builder.Targets.RaidTarget = mine;
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod("FindRaidTarget", flags);

                Assert.That(find.Invoke(builder.Targets, new object[] { Vector3.zero, 0f }),
                    Is.SameAs(!allied && remembered ? mine : structure));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(structureView);
                UnityEngine.Object.DestroyImmediate(mineView);
                UnityEngine.Object.DestroyImmediate(scoutView);
            }
        }

        [TestCase("FindClosestKnownShip")]
        [TestCase("FindLocalThreat")]
        [TestCase("FindRaidTarget")]
        public void RememberedTargets_RequireCurrentVisibilityIncludingCachedPick(string selector)
        {
            GameObject targetView = new GameObject("Target");
            GameObject scoutView = new GameObject("Scout");
            try
            {
                targetView.transform.position = Vector3.right * 10f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                EntityLocator locator = new EntityLocator();
                FakeEntity target = new FakeEntity(new FakeHealthModel(targetView.transform), TestPlayers.Human, 1)
                    { IsUnit = selector != "FindRaidTarget" };
                locator.AddEntity(target);
                TeamIntelRegistry registry = new TeamIntelRegistry();
                if (target.IsUnit)
                {
                    registry.Get(owner.Team).Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR),
                        TestPlayers.Human, new FormationPoint(10f, 0f), 1f, 0f, 1f, 0f));
                }

                VisionService vision = new VisionService(roster, true, () => 0f);
                vision.Register(owner.Id, scoutView.transform, 20f);
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null, registry, vision, owner, null, new TestHazards(),
                    null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                MethodInfo find = typeof(EnemyTargetFinder).GetMethod(selector, flags);
                object[] args = { Vector3.zero, 0f };
                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(target));
                builder.Targets.LocalThreat = target;
                builder.Targets.RaidTarget = target;

                // Last-seen position remains visible, but the target has moved outside team vision.
                targetView.transform.position = Vector3.right * 100f;
                Assert.That(find.Invoke(builder.Targets, args), Is.Null);
                scoutView.transform.position = targetView.transform.position;
                // EditMode assertions share a frame; registration refreshes the per-frame vision snapshot.
                vision.Register(owner.Id, scoutView.transform, 20f);
                Assert.That(find.Invoke(builder.Targets, args), Is.SameAs(target));
                vision.Unregister(scoutView.transform);
                Assert.That(find.Invoke(builder.Targets, args), Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(targetView);
                UnityEngine.Object.DestroyImmediate(scoutView);
            }
        }

        [Test]
        public void CaptureZone_CommitsFastestShipAndRemainderGuardsTheBody()
        {
            FakeShip slow = new FakeShip(id: 1, position: Vector3.zero) { NavigationSpeed = 1f,
                CurrentOrder = UnitOrderType.Attack };
            FakeShip fast = new FakeShip(id: 2, position: Vector3.right) { NavigationSpeed = 4f };
            FakeOrderService orders = new FakeOrderService();
            EnemyStrategicContext context = Context(new IShipEntity[] { slow, fast });

            new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 1, reason: "test"), context);

            Assert.That(orders.Calls[0].Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(orders.Calls[0].Receivers[0].Id, Is.EqualTo(fast.EntityId));
            // W31: an uncommitted ship is never left on order None; without a gather point it guards the body.
            Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Stop), Is.False);
            Assert.That(orders.Calls.Single(call => call.Receivers.Any(r => r.Id == slow.EntityId)).Action,
                Is.EqualTo(UnitOrderAction.Guard));
        }

        [Test]
        public void CaptureZone_UncommittedShipHoldsAtTheGatherPoint()
        {
            FakeShip slow = new FakeShip(id: 1, position: Vector3.zero) { NavigationSpeed = 1f };
            FakeShip fast = new FakeShip(id: 2, position: Vector3.right) { NavigationSpeed = 4f };
            FakeOrderService orders = new FakeOrderService();
            Vector3 gather = new Vector3(-400f, 0f, 300f);
            EnemyStrategicContext context = Context(new IShipEntity[] { slow, fast }, guardPosition: gather);

            new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 1, reason: "test"), context);

            var hold = orders.Calls.Single(call => call.Receivers.Any(r => r.Id == slow.EntityId));
            Assert.That(hold.Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(hold.Point, Is.EqualTo(gather));
        }

        [Test]
        public void CaptureZone_ZoneForceCommitsEveryShip()
        {
            FakeShip slow = new FakeShip(id: 1, position: Vector3.zero) { NavigationSpeed = 1f };
            FakeShip fast = new FakeShip(id: 2, position: Vector3.right) { NavigationSpeed = 4f };
            FakeOrderService orders = new FakeOrderService();
            EnemyStrategicContext context = Context(new IShipEntity[] { slow, fast });
            context.IsZoneForce = true;

            new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 1, reason: "test"), context);

            // The allocator sized the zone force; the commit ratio does not trim it again (W31).
            Assert.That(orders.Calls.Where(call => call.Action == UnitOrderAction.AttackMove)
                .SelectMany(call => call.Receivers).Select(r => r.Id),
                Is.EquivalentTo(new[] { slow.EntityId, fast.EntityId }));
        }

        [Test]
        public void CaptureZone_LargeForceAssemblesBeforeAdvancing()
        {
            var ships = new List<IShipEntity>();
            for (int i = 0; i < 6; i++)
            {
                ships.Add(new FakeShip(i < 4 ? Vector3.zero : Vector3.right * FleetCohesion.RADIUS * 3f, i + 1));
            }

            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var decision = new EnemyStrategicDecision(state: EnemyStrategicState.CaptureZone,
                committedShipCount: 6, reason: "test");

            executor.Execute(decision, Context(ships));

            Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.AttackMove), Is.False);
            Assert.That(executor.BodyCount, Is.EqualTo(4));
            Assert.That(executor.RallyingCount, Is.EqualTo(2));
            foreach (FakeShip ship in ships)
            {
                ship.WorldPosition = Vector3.zero;
            }

            orders.Calls.Clear();
            executor.Execute(decision, Context(ships));
            Assert.That(orders.Calls.Where(call => call.Action == UnitOrderAction.AttackMove)
                .Sum(call => call.Receivers.Count),
                Is.EqualTo(6));
        }

        [Test]
        public void HuntFleet_UsesAllUsefulCommittedShipsAgainstUndefendedTarget()
        {
            var screen = new FakeShip(Vector3.zero, 1);
            var strike = new FakeShip(Vector3.zero, 2);
            GameObject view = new GameObject("Target");
            try
            {
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var forces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [screen] = CombatForce(100f, 0.1f, 20f),
                    [strike] = CombatForce(100f, 20f)
                };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                executor.Execute(new EnemyStrategicDecision(state: EnemyStrategicState.HuntFleet, committedShipCount: 2, reason: "test"),
                    Context(new IShipEntity[] { screen, strike }, target, shipForces: forces));

                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Receivers.Select(entity => entity.Id),
                    Is.EquivalentTo(new long[] { strike.EntityId, screen.EntityId }));
                Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Guard), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // X1, X8: without a secured center the assault force is the capitals; every other ship still gets an order.
        [Test]
        public void AssaultBase_ShipsOutsideTheCapitalForceHoldAtTheGatherPoint()
        {
            var capital = new FakeShip(Vector3.zero, 1);
            var corvette = new FakeShip(Vector3.right, 2);
            GameObject view = new GameObject("Base");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var forces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [capital] = CombatForce(100f, 20f),
                    [corvette] = CombatForce(100f, 20f)
                };
                Vector3 gather = new Vector3(-500f, 0f, 0f);
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                executor.Execute(new EnemyStrategicDecision(state: EnemyStrategicState.AssaultBase,
                        committedShipCount: 2, reason: "test"),
                    Context(new IShipEntity[] { capital, corvette }, shipForces: forces, baseTarget: station,
                        assaultCapitals: new IShipEntity[] { capital }, guardPosition: gather));

                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Receivers.Select(entity => entity.Id), Is.EqualTo(new long[] { capital.EntityId }));
                OrderCall hold = orders.Calls.Single(call => call.Action == UnitOrderAction.AttackMove);
                Assert.That(hold.Receivers.Select(entity => entity.Id), Is.EqualTo(new long[] { corvette.EntityId }));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // N1: an assault ship the strike on a station defender cannot use pushes on to the station instead of
        // holding at the gather point; a ship outside the assault force still holds there.
        [Test]
        public void AssaultBase_EligibleShipsOutsideTheDefenderStrikePushOnToTheStation()
        {
            var striker = new FakeShip(Vector3.zero, 1);
            var heavy = new FakeShip(Vector3.right, 2);
            var corvette = new FakeShip(Vector3.left, 3);
            GameObject stationView = new GameObject("Base");
            GameObject defenderView = new GameObject("Defender");
            try
            {
                stationView.transform.position = new Vector3(2000f, 0f, 0f);
                defenderView.transform.position = new Vector3(800f, 0f, 0f);
                var station = new FakeEntity(new FakeHealthModel(stationView.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 4);
                var defender = new FakeEntity(new FakeHealthModel(defenderView.transform)
                    { Hull = 100f, Shields = 0f, ShipClass = ShipClass.Fighter }, TestPlayers.Human, 5);
                var forces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [striker] = CombatForce(100f, 20f, fighterDps: 20f),
                    [heavy] = CombatForce(100f, 20f),
                    [corvette] = CombatForce(100f, 20f, fighterDps: 20f)
                };
                var targetForces = new Dictionary<IEntity, ForceComposition>
                {
                    [station] = new ForceComposition(),
                    [defender] = new ForceComposition()
                };
                Vector3 gather = new Vector3(-500f, 0f, 0f);
                var orders = new FakeOrderService();
                EnemyStrategicContext context = Context(new IShipEntity[] { striker, heavy, corvette },
                    shipForces: forces, targetForces: targetForces, baseTarget: station,
                    assaultCapitals: new IShipEntity[] { striker, heavy }, guardPosition: gather);
                context.AssaultTarget = defender;

                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(
                    new EnemyStrategicDecision(state: EnemyStrategicState.AssaultBase, committedShipCount: 3,
                        reason: "test"), context);

                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Receivers.Select(entity => entity.Id), Is.EqualTo(new long[] { striker.EntityId }));
                Assert.That(orders.Calls.Where(call => call.Action == UnitOrderAction.AttackMove &&
                        call.Point == stationView.transform.position).SelectMany(call => call.Receivers)
                    .Select(entity => entity.Id), Is.EqualTo(new long[] { heavy.EntityId }),
                    "The capital the defender strike cannot use pushes on to the station.");
                Assert.That(orders.Calls.Where(call => call.Point == gather).SelectMany(call => call.Receivers)
                    .Select(entity => entity.Id), Is.EqualTo(new long[] { corvette.EntityId }),
                    "Only the ship outside the assault force holds at the gather point.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stationView);
                UnityEngine.Object.DestroyImmediate(defenderView);
            }
        }

        // S4: in the end game the whole fleet strikes; no ship is left holding at the gather point.
        [Test]
        public void AssaultBase_EndGameSendsEveryShip()
        {
            var capital = new FakeShip(Vector3.zero, 1);
            var corvette = new FakeShip(Vector3.right, 2);
            GameObject view = new GameObject("Base");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var forces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [capital] = CombatForce(100f, 20f),
                    [corvette] = CombatForce(100f, 20f)
                };
                Vector3 gather = new Vector3(-500f, 0f, 0f);
                var orders = new FakeOrderService();
                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(new EnemyStrategicDecision(
                        state: EnemyStrategicState.AssaultBase, committedShipCount: 2, reason: "test"),
                    Context(new IShipEntity[] { capital, corvette }, shipForces: forces, baseTarget: station,
                        assaultCapitals: new IShipEntity[] { capital }, guardPosition: gather, isEndGame: true));

                Assert.That(orders.Calls.Where(call => call.Point == gather), Is.Empty,
                    "No ship holds at the gather point.");
                Assert.That(orders.Calls.SelectMany(call => call.Receivers).Select(entity => entity.Id),
                    Is.SupersetOf(new long[] { capital.EntityId, corvette.EntityId }), "Every ship gets a strike order.");
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // Focus fire (approach 5): a marker attack fills the difficulty-scaled cap with the nearest ships.
        // A tough target takes the difficulty-scaled cap; a weak one only the nearest ship, which kills it within
        // EnemyStrikeRules.KILL_SECONDS (user 2026-12-07: no overkill). The rest attack-move on.
        [TestCase(true)]
        [TestCase(false)]
        public void MarkerAttack_NearestShipsFillTheScaledCapAndTheRestAttackMoveToTheTarget(bool toughTarget)
        {
            const int CAP = 2;
            IShipEntity[] ships =
            {
                new FakeShip(new Vector3(100f, 0f, 0f), 1), new FakeShip(new Vector3(400f, 0f, 0f), 2),
                new FakeShip(new Vector3(200f, 0f, 0f), 3), new FakeShip(new Vector3(300f, 0f, 0f), 4)
            };
            GameObject view = new GameObject("Target");
            try
            {
                var health = toughTarget
                    ? new FakeHealthModel(view.transform) { Hull = 1e9f, Shields = 0f }
                    : new FakeHealthModel(view.transform) { Hull = 1f, Shields = 0f };
                var target = new FakeEntity(health, TestPlayers.Human, 9);
                var marker = new TacticalMarker(-101L, TacticalMarkerType.Attack, TestPlayers.SecondEnemy,
                    default, Vector3.zero, -1, 0f, 10f);
                var orders = new FakeOrderService();
                EnemyStrategicContext context = Context(ships);

                new EnemyTaskForceExecutor(orders, new CappedFocusFireSlots(CAP)).ExecuteMarker(marker, target,
                    context, "test");

                int limit = toughTarget ? Math.Max(1, Mathf.CeilToInt(
                    CAP * EnemyAiDifficultyProfile.Get(context.Snapshot.Difficulty).FocusFireScale)) : 1;
                long[] byDistance = ships.OrderBy(ship => ship.WorldPosition.x).Select(ship => ship.EntityId).ToArray();
                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Receivers.Select(entity => entity.Id), Is.EquivalentTo(byDistance.Take(limit)));
                OrderCall move = orders.Calls.Single(call => call.Action == UnitOrderAction.AttackMove);
                Assert.That(move.Receivers.Select(entity => entity.Id), Is.EquivalentTo(byDistance.Skip(limit)));
                Assert.That(move.Point, Is.EqualTo(view.transform.position));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // Focus fire (approach 5): strike ships past the cap attack-move, and are not re-sent while they still do (E9).
        [Test]
        public void StrikeOverflow_AttackMovesOnceAndIsNotResent()
        {
            var capital = new FakeShip(Vector3.zero, 1);
            var corvette = new FakeShip(Vector3.right, 2);
            GameObject view = new GameObject("Base");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var forces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [capital] = CombatForce(100f, 20f),
                    [corvette] = CombatForce(100f, 20f)
                };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, new CappedFocusFireSlots(1));
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.AssaultBase,
                    committedShipCount: 2, reason: "test");
                EnemyStrategicContext context = Context(new IShipEntity[] { capital, corvette }, shipForces: forces,
                    baseTarget: station, assaultCapitals: new IShipEntity[] { capital }, isEndGame: true);

                executor.Execute(decision, context);

                long[] attackers = orders.Calls.Where(call => call.Action == UnitOrderAction.Attack)
                    .SelectMany(call => call.Receivers).Select(entity => entity.Id).ToArray();
                Assert.That(attackers, Has.Length.EqualTo(1), "A cap of 1 leaves one ship on the attack order.");
                FakeShip overflow = attackers[0] == capital.EntityId ? corvette : capital;
                FakeShip striker = overflow == capital ? corvette : capital;
                Assert.That(orders.Calls.Where(call => call.Action == UnitOrderAction.AttackMove)
                    .SelectMany(call => call.Receivers).Select(entity => entity.Id), Has.Member(overflow.EntityId));

                striker.CurrentOrder = UnitOrderType.Attack;
                overflow.CurrentOrder = UnitOrderType.AttackMove;
                orders.Calls.Clear();
                executor.Execute(decision, context);

                Assert.That(orders.Calls.SelectMany(call => call.Receivers).Select(entity => entity.Id),
                    Has.No.Member(overflow.EntityId), "An attack-moving overflow ship is not ordered again.");
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // Faction sweep 2026-12-05: a ship still attacking its own target in reach was pushed into the focus-fire
        // overflow every tick; the attack-move was refused by the order dwell and then cut the attack.
        [Test]
        public void StrikeOverflow_AShipKeepingItsOwnTargetIsNotSentToTheOverflow()
        {
            var keeper = new FakeShip(Vector3.zero, 1);
            var other = new FakeShip(Vector3.right * 50f, 2);
            var firstView = new GameObject("First");
            var secondView = new GameObject("Second");
            var clock = new BattleClock(new SkirmishStateModel());
            try
            {
                firstView.transform.position = Vector3.forward * 100f;
                secondView.transform.position = Vector3.right * 400f;
                var first = new FakeEntity(new FakeHealthModel(firstView.transform), TestPlayers.Human, 5);
                var second = new FakeEntity(new FakeHealthModel(secondView.transform), TestPlayers.Human, 6);
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, new CappedFocusFireSlots(1));
                var decision = new EnemyStrategicDecision("test", EnemyStrategicState.EngageLocal, 2);
                EnemyStrategicContext Fight(IEntity target)
                {
                    EnemyStrategicContext context = Context(new IShipEntity[] { keeper, other },
                        localThreatTarget: target);
                    foreach (FakeEntity receiver in context.Receivers.Values)
                    {
                        receiver.WeaponRange = 500f;
                    }

                    return context;
                }

                executor.Execute(decision, Fight(first));
                Assert.That(orders.Calls.Where(call => call.Action == UnitOrderAction.Attack)
                    .SelectMany(call => call.Receivers).Select(entity => entity.Id),
                    Is.EquivalentTo(new[] { keeper.EntityId }), "The nearer ship holds the one attack slot.");

                keeper.CurrentOrder = UnitOrderType.Attack;
                other.CurrentOrder = UnitOrderType.AttackMove;
                orders.Calls.Clear();
                // The overflow ship's hold on the target it was sent to has run out; only the keeper stays.
                clock.Restore(EnemyTargetCommitment.MIN_TARGET_SECONDS);
                executor.Execute(decision, Fight(second));

                Assert.That(orders.Calls.SelectMany(call => call.Receivers).Select(entity => entity.Id),
                    Has.No.Member(keeper.EntityId), "The keeper still attacks its own target in reach.");
                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Target, Is.SameAs(second));
                Assert.That(attack.Receivers.Select(entity => entity.Id), Is.EquivalentTo(new[] { other.EntityId }));
            }
            finally
            {
                clock.Restore(0f);
                UnityEngine.Object.DestroyImmediate(firstView);
                UnityEngine.Object.DestroyImmediate(secondView);
            }
        }

        // Faction sweep 2026-12-05: leaders at the unit cap held 0–1 capitals and never assaulted. At the cap a capital
        // cannot join, so a decisive or end-game 2 : 1 fleet goes without them; otherwise the 3-capital rule stays.
        [TestCase(0, true, false, false, false, 0.5f, true, TestName = "AllyAssault_NeedsNoCapitals")]
        [TestCase(3, false, false, false, false, 1f, true, TestName = "ThreeCapitals_Pass")]
        [TestCase(1, false, true, true, false, 1f, true, TestName = "Capped_DecisiveSurplus_Passes")]
        [TestCase(1, false, true, false, true, 2f, true, TestName = "Capped_EndGameTwoToOne_Passes")]
        [TestCase(1, false, true, false, true, 1.5f, false, TestName = "Capped_EndGameBelowTwoToOne_Fails")]
        [TestCase(1, false, false, true, true, 2.2f, false, TestName = "NotCapped_BelowPush_StillNeedsCapitals")]
        [TestCase(0, false, false, false, false, EnemyStrategicContextBuilder.PUSH_ADVANTAGE, true,
            TestName = "PushAdvantage_NeedsNoCapitals")]
        public void AssaultCapitalGate(int capitals, bool allyAssault, bool capped, bool decisive, bool endGame,
            float assaultRaw, bool expected)
        {
            Assert.That(EnemyStrategicContextBuilder.HasAssaultCapitals(capitals, allyAssault, capped, decisive, endGame,
                assaultRaw), Is.EqualTo(expected));
        }


        // Battle 20261210_134157: two fleets rated the human base at assaultRaw >= 3 and idled 6.5 min because no
        // reinforcement plan stood. A push (PUSH_ADVANTAGE, the base's defense included) needs no plan; below it the
        // plan term stays.
        [TestCase(EnemyStrategicContextBuilder.PUSH_ADVANTAGE, false, false, false, false, false, true,
            TestName = "AssaultPlan_PushNeedsNoReinforcementPlan")]
        [TestCase(EnemyStrategicContextBuilder.PUSH_ADVANTAGE * 0.9f, false, false, true, true, true, false,
            TestName = "AssaultPlan_BelowPushWithoutPlanFails")]
        [TestCase(EnemyStrategicContextBuilder.PUSH_ADVANTAGE * 0.9f, false, true, true, false, false, true,
            TestName = "AssaultPlan_BelowPushWithPlanAndZoneMajorityPasses")]
        [TestCase(EnemyStrategicContextBuilder.PUSH_ADVANTAGE * 0.9f, true, false, false, false, false, true,
            TestName = "AssaultPlan_AllyAssaultNeedsNoPlan")]
        [TestCase(0.9f, true, true, true, true, true, false, TestName = "AssaultPlan_BelowEvenFails")]
        public void AssaultPlanGate(float assaultRaw, bool allyAssault, bool plan, bool zoneMajority, bool decisive,
            bool endGame, bool expected)
        {
            Assert.That(EnemyStrategicContextBuilder.IsAssaultPlanned(assaultRaw, allyAssault, plan, zoneMajority,
                decisive, endGame), Is.EqualTo(expected));
        }

        // F2 (battle 20261214_190313): the only real assault entered at 1.05 and left at 1.00 nine seconds later. An
        // assault under way goes on above the keep line and for its minimum time.
        [Test]
        public void KeepsAssault_HoldsBelowTheEntryLineAndForItsMinimumTime()
        {
            const float KEEP = EnemyStrategicContextBuilder.ASSAULT_KEEP_ADVANTAGE;
            const float LONG = EnemyStrategicContextBuilder.MIN_ASSAULT_SECONDS + 1f;
            Assert.That(KEEP, Is.LessThan(1f), "Keep line below the entry line.");
            Assert.That(EnemyStrategicContextBuilder.KeepsAssault(true, 1f, LONG), Is.True, "Entered at 1.05, now 1.00.");
            Assert.That(EnemyStrategicContextBuilder.KeepsAssault(true, KEEP * 0.8f, LONG), Is.False, "Below the keep line.");
            Assert.That(EnemyStrategicContextBuilder.KeepsAssault(true, KEEP * 0.8f, 1f), Is.True, "Minimum time.");
            Assert.That(EnemyStrategicContextBuilder.KeepsAssault(false, 3f, 1f), Is.False, "No assault under way.");
        }

        // F5 (battle 20261214_190313): assaultRaw 1.0–1.3 with the center and most zones for 15 min, gate shut by 0
        // capitals. Holding both, the center push line opens it.
        [TestCase(true, true, 1f, true)]
        [TestCase(true, false, 1f, false)]
        [TestCase(false, true, 1f, false)]
        [TestCase(true, true, 0.9f, false)]
        public void CenterPush_NeedsCenterZoneMajorityAndThePushLine(bool center, bool majority, float lineShare,
            bool expected) =>
            Assert.That(EnemyStrategicContextBuilder.IsCenterPush(
                EnemyStrategicContextBuilder.CENTER_PUSH_ADVANTAGE * lineShare, center, majority), Is.EqualTo(expected));

        // S5: an allied station's defence attacks the known attacker instead of attack-moving to the station.
        [Test]
        public void AllyDefenseAnswer_AttacksTheKnownAttacker()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            GameObject view = new GameObject("Attacker");
            try
            {
                var attacker = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, 5);
                var marker = new TacticalMarker(-101L, TacticalMarkerType.Defend, TestPlayers.SecondEnemy,
                    default, new Vector3(300f, 0f, 0f), -1, 0f, 10f);
                var orders = new FakeOrderService();

                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).ExecuteMarker(marker, attacker,
                    Context(new IShipEntity[] { ship }), "test");

                OrderCall call = orders.Calls.Single();
                Assert.That(call.Action, Is.EqualTo(UnitOrderAction.Attack));
                Assert.That(call.Target, Is.SameAs(attacker));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // 2026-11-27 online match: every capital waited in the build queue at the field cap. The end-game assault sends
        // the whole fleet, so it assembles from it; a capital strike outside the end game still needs landed capitals.
        [TestCase(true)]
        [TestCase(false)]
        public void AssaultBase_WithNoLandedCapitals_AssemblesOnlyInTheEndGame(bool endGame)
        {
            var first = new FakeShip(Vector3.zero, 1);
            var second = new FakeShip(Vector3.right, 2);
            GameObject view = new GameObject("Base");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.AssaultBase,
                    committedShipCount: 2, reason: "test");
                EnemyStrategicContext context = Context(new IShipEntity[] { first, second }, baseTarget: station,
                    assaultCapitals: Array.Empty<IShipEntity>(), isEndGame: endGame);
                var executor = new EnemyTaskForceExecutor(new FakeOrderService(), UnlimitedFocusFireSlots.Instance);

                Assert.That(executor.CanAssemble(decision, context), Is.EqualTo(endGame));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [Test]
        public void HuntFleet_SelectedAntiFighterCounterActivelyEngagesDefenders()
        {
            var screen = new FakeShip(Vector3.zero, 1);
            var strike = new FakeShip(Vector3.zero, 2);
            GameObject view = new GameObject("Target");
            try
            {
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var forces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [screen] = CombatForce(100f, 0f, 20f),
                    [strike] = CombatForce(100f, 20f)
                };
                var defenders = new Dictionary<IEntity, ForceComposition>
                {
                    [target] = CombatForce(100f, 10f, shipClass: ShipClass.Fighter)
                };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.HuntFleet,
                    committedShipCount: 2, reason: "test");
                EnemyStrategicContext context = Context(new IShipEntity[] { screen, strike }, target,
                    shipForces: forces, targetForces: defenders);

                Assert.That(executor.CanAssemble(decision, context), Is.True);
                executor.Execute(decision, context);

                Assert.That(executor.BodyCount, Is.EqualTo(2), "Both strike and counter are required for readiness.");
                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Receivers.Select(entity => entity.Id), Is.EqualTo(new long[] { strike.EntityId }));
                OrderCall screenOrder = orders.Calls.Single(call => call.Action == UnitOrderAction.AttackMove);
                Assert.That(screenOrder.Receivers.Select(entity => entity.Id), Is.EqualTo(new long[] { screen.EntityId }));
                Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Guard), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HuntFleet_WaitsForRequiredStrikeMembersBeforeLaunching(bool defended)
        {
            var first = new FakeShip(Vector3.zero, 1);
            var second = new FakeShip(Vector3.right * FleetCohesion.RADIUS * 3f, 2);
            GameObject view = new GameObject("Target");
            try
            {
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var defenders = new Dictionary<IEntity, ForceComposition>
                {
                    [target] = defended ? CombatForce(150f, 15f) : new ForceComposition()
                };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.HuntFleet, committedShipCount: 2, reason: "test");
                executor.Execute(decision, Context(new IShipEntity[] { first, second }, target,
                    targetForces: defenders));

                Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Attack), Is.False);
                OrderCall rally = orders.Calls.Single(call => call.Action == UnitOrderAction.Guard);
                Assert.That(rally.Receivers.Select(entity => entity.Id), Is.EqualTo(new long[] { second.EntityId }));
                Assert.That(rally.Target.Id, Is.EqualTo(first.EntityId));

                second.WorldPosition = Vector3.right * 10f;
                orders.Calls.Clear();
                executor.Execute(decision, Context(new IShipEntity[] { first, second }, target,
                    targetForces: defenders));

                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Receivers.Select(entity => entity.Id),
                    Is.EquivalentTo(new long[] { first.EntityId, second.EntityId }));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [Test]
        public void HuntFleet_StopsAllocatingScreensOnceDefenderDemandIsCovered()
        {
            var strike = new FakeShip(Vector3.zero, 1);
            var first = new FakeShip(Vector3.zero, 2);
            var second = new FakeShip(Vector3.zero, 3);
            var third = new FakeShip(Vector3.zero, 4);
            GameObject view = new GameObject("Target");
            try
            {
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 5);
                var forces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [strike] = CombatForce(100f, 20f),
                    [first] = CombatForce(100f, 1f, 100f),
                    [second] = CombatForce(100f, 1f, 100f),
                    [third] = CombatForce(100f, 1f, 100f)
                };
                var defenders = new Dictionary<IEntity, ForceComposition>
                {
                    [target] = CombatForce(100f, 10f, shipClass: ShipClass.Fighter)
                };
                var orders = new FakeOrderService();
                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(new EnemyStrategicDecision(
                    state: EnemyStrategicState.HuntFleet, committedShipCount: 4, reason: "test"),
                    Context(new IShipEntity[] { strike, first, second, third }, target,
                        shipForces: forces, targetForces: defenders));

                Assert.That(orders.Calls.Single(call => call.Action == UnitOrderAction.Attack).Receivers.Count,
                    Is.EqualTo(3));
                Assert.That(orders.Calls.Single(call => call.Action == UnitOrderAction.AttackMove).Receivers.Count,
                    Is.EqualTo(1));
                Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Guard), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [Test]
        public void DefendBase_InterceptsSiegeAt1755ButKeepsLeashBounded()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            var stationView = new GameObject("Station");
            var attackerView = new GameObject("Siege attacker");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 2);
                var attacker = new FakeEntity(new FakeHealthModel(attackerView.transform), TestPlayers.Human, 3)
                    { WeaponRange = 1755f };
                attackerView.transform.position = Vector3.right * 1755f;
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var decision = new EnemyStrategicDecision("test", EnemyStrategicState.DefendBase, 1);
                executor.Execute(decision, Context(new[] { ship }, ownBase: station, defenseTarget: attacker));
                Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.Attack));
                Assert.That(orders.Calls.Single().Target, Is.SameAs(attacker));

                orders.Calls.Clear();
                attackerView.transform.position = Vector3.right * 5000f;
                executor.Execute(decision, Context(new[] { ship }, ownBase: station, defenseTarget: attacker));
                Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Attack), Is.False);
                Assert.That(orders.Calls.Single().Point.magnitude,
                    Is.LessThanOrEqualTo(station.NavigationRadius + 1755f + 300f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(attackerView);
                UnityEngine.Object.DestroyImmediate(stationView);
            }
        }

        // 19:24 log: the nearer defender took the attack from the slot holder every cycle, so both flipped between an
        // overflow attack-move and a defense point. The holder keeps the intercept; the nearer ship holds a point.
        [Test]
        public void DefendBase_SlotHolderKeepsTheInterceptOverANearerDefender()
        {
            var near = new FakeShip(Vector3.right * 10f, 1);
            var holder = new FakeShip(Vector3.right * 200f, 4);
            var stationView = new GameObject("Station");
            var attackerView = new GameObject("Attacker");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 2);
                var attacker = new FakeEntity(new FakeHealthModel(attackerView.transform), TestPlayers.Human, 3)
                    { WeaponRange = 300f };
                attackerView.transform.position = Vector3.right * 600f;
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, new HeldFocusFireSlots(holder.EntityId));

                executor.Execute(new EnemyStrategicDecision("test", EnemyStrategicState.DefendBase, 2),
                    Context(new IShipEntity[] { near, holder }, ownBase: station, defenseTarget: attacker));

                long[] attackers = orders.Calls.Where(call => call.Action == UnitOrderAction.Attack)
                    .SelectMany(call => call.Receivers).Select(entity => entity.Id).ToArray();
                Assert.That(attackers, Is.EqualTo(new[] { holder.EntityId }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(attackerView);
                UnityEngine.Object.DestroyImmediate(stationView);
            }
        }

        [Test]
        public void DefendBase_SameRangeShipsReceiveSeparateThreatFacingSlots()
        {
            var first = new FakeShip(Vector3.zero, 1);
            var second = new FakeShip(Vector3.zero, 2);
            var stationView = new GameObject("Station");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 3);
                var pressure = new EnemyStationPressureTracker();
                pressure.Update(station.Id, 100f, 100f, BattleClock.CurrentElapsed, station.Id);
                pressure.ObserveThreatPosition(0f, 0f, 2000f);
                var orders = new FakeOrderService();
                var context = Context(new IShipEntity[] { first, second }, ownBase: station, stationPressure: pressure);
                foreach (FakeEntity receiver in context.Receivers.Values)
                {
                    receiver.WeaponRange = 500f;
                }

                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(
                    new EnemyStrategicDecision("test", EnemyStrategicState.DefendBase, 2),
                    context);

                OrderCall call = orders.Calls.Single();
                Assert.That(call.Receivers.Count, Is.EqualTo(2));
                Assert.That(call.Destinations[0].x * call.Destinations[1].x, Is.LessThan(0f));
                Assert.That(call.Destinations.All(point => point.z > 0f), Is.True);
                Assert.That(Vector3.Distance(call.Destinations[0], call.Destinations[1]),
                    Is.GreaterThan(first.NavigationRadius + second.NavigationRadius));
            }
            finally { UnityEngine.Object.DestroyImmediate(stationView); }
        }


        // Battle 2026-12-01 19:07: ring slots followed station distance; defenders passing each other swapped points and
        // were re-ordered every decision (1,068 flips under 1 s), circling the station.
        [Test]
        public void DefendBase_RingSlotsStayWhenDefendersChangeTheirDistanceOrder()
        {
            var ships = new[]
            {
                new FakeShip(Vector3.right * 300f, 1), new FakeShip(Vector3.right * 400f, 2),
                new FakeShip(Vector3.right * 500f, 3), new FakeShip(Vector3.right * 600f, 4)
            };
            GameObject stationView = new GameObject("Station");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 10);
                var pressure = new EnemyStationPressureTracker();
                pressure.Update(station.Id, 100f, 100f, BattleClock.CurrentElapsed);
                pressure.Update(station.Id, 99f, 100f, BattleClock.CurrentElapsed, station.Id);
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.DefendBase,
                    committedShipCount: ships.Length, reason: "test");
                EnemyStrategicContext context = Context(ships, ownBase: station, stationPressure: pressure);
                foreach (FakeEntity receiver in context.Receivers.Values)
                {
                    receiver.WeaponRange = 500f;
                }

                executor.Execute(decision, context);
                Assert.That(orders.Calls.Single().Destinations.Count, Is.EqualTo(ships.Length));

                // The defenders fly on: the nearest is now the farthest and the order by distance is reversed.
                for (int i = 0; i < ships.Length; i++)
                {
                    ships[i].WorldPosition = Vector3.right * (900f - 100f * i);
                }

                orders.Calls.Clear();
                executor.Execute(decision, context);

                Assert.That(orders.Calls, Is.Empty, "Every defender keeps its point.");
            }
            finally { UnityEngine.Object.DestroyImmediate(stationView); }
        }

        // Battle 2026-12-01 20:00: ships passing each other at the edge of the committed count swapped between a
        // defense point and the gather point.
        [Test]
        public void DefendBase_ADefenderStaysCommittedWhenAReserveShipComesNearer()
        {
            var defender = new FakeShip(Vector3.right * 300f, 1);
            var reserve = new FakeShip(Vector3.right * 600f, 2);
            GameObject stationView = new GameObject("Station");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 10);
                var pressure = new EnemyStationPressureTracker();
                pressure.Update(station.Id, 100f, 100f, BattleClock.CurrentElapsed);
                pressure.Update(station.Id, 99f, 100f, BattleClock.CurrentElapsed, station.Id);
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.DefendBase,
                    committedShipCount: 1, reason: "test");
                EnemyStrategicContext context = Context(new[] { defender, reserve }, ownBase: station,
                    stationPressure: pressure);
                foreach (FakeEntity receiver in context.Receivers.Values)
                {
                    receiver.WeaponRange = 500f;
                }

                executor.Execute(decision, context);
                OrderCall defend = orders.Calls.Single(call => call.Destinations != null);
                Assert.That(defend.Receivers.Single().Id, Is.EqualTo(context.Receivers[defender].Id));

                reserve.WorldPosition = Vector3.right * 100f;
                defender.WorldPosition = Vector3.right * 400f;
                orders.Calls.Clear();
                executor.Execute(decision, context);

                Assert.That(orders.Calls.Where(call => call.Destinations != null), Is.Empty,
                    "The defender keeps its point; the nearer reserve ship is not swapped in.");
            }
            finally { UnityEngine.Object.DestroyImmediate(stationView); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DefendBase_FacesKnownThreatOrUsesRingWithoutRepullingCompletedOrders(bool hasBearing)
        {
            var ship = new FakeShip(Vector3.right * 4000f, 1);
            GameObject stationView = new GameObject("Station");
            try
            {
                stationView.transform.position = Vector3.left * 1000f;
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 2);
                var pressure = new EnemyStationPressureTracker();
                pressure.Update(station.Id, 100f, 100f, BattleClock.CurrentElapsed);
                pressure.Update(station.Id, 99f, 100f, BattleClock.CurrentElapsed, station.Id);
                if (hasBearing)
                {
                    pressure.ObserveThreatPosition(-1000f, 0f, 4000f);
                }

                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.DefendBase,
                    committedShipCount: 1, reason: "test");
                EnemyStrategicContext context = Context(new[] { ship }, ownBase: station, stationPressure: pressure);
                ((FakeEntity)context.Receivers[ship]).WeaponRange = 5000f;

                executor.Execute(decision, context);

                Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.AttackMove));
                Vector3 offset = orders.Calls.Single().Point - stationView.transform.position;
                Assert.That(offset.magnitude, Is.GreaterThan(station.NavigationRadius));
                Assert.That(offset.magnitude, Is.LessThanOrEqualTo(station.NavigationRadius + 1500f));
                Assert.That(Vector3.Dot(offset.normalized, hasBearing ? Vector3.forward : Vector3.right),
                    Is.GreaterThan(0.99f));
                ship.CurrentOrder = UnitOrderType.None;
                orders.Calls.Clear();
                executor.Execute(decision, context);
                Assert.That(orders.Calls, Is.Empty, "Completed defense orders must not pull ships home again.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stationView);
            }
        }

        [Test]
        public void HuntFleet_WaitingBodyKeepsExistingGuardOrders()
        {
            var anchor = new FakeShip(Vector3.zero, 1);
            var escort = new FakeShip(Vector3.right * 10f, 2);
            var distant = new FakeShip(Vector3.right * FleetCohesion.RADIUS * 3f, 3);
            GameObject view = new GameObject("Target");
            try
            {
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 4);
                var defenders = new Dictionary<IEntity, ForceComposition> { [target] = CombatForce(250f, 25f) };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var decision = new EnemyStrategicDecision(state: EnemyStrategicState.HuntFleet,
                    committedShipCount: 3, reason: "test");
                EnemyStrategicContext context = Context(new IShipEntity[] { anchor, escort, distant }, target,
                    targetForces: defenders);
                executor.Execute(decision, context);
                Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Attack), Is.False);
                Assert.That(orders.Calls.Where(call => call.Action == UnitOrderAction.Guard)
                    .SelectMany(call => call.Receivers).Select(entity => entity.Id),
                    Is.EquivalentTo(new long[] { escort.EntityId, distant.EntityId }));
                escort.CurrentOrder = UnitOrderType.Guard;
                distant.CurrentOrder = UnitOrderType.Guard;
                orders.Calls.Clear();

                executor.Execute(decision, context);

                Assert.That(orders.Calls, Is.Empty);
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // Battle 2026-12-04: AI strike retargets sent Nebulon-Bs after squadrons (93 hull turns). Only anti-strikecraft
        // escorts attack a squadron; the others attack-move to it and leave it to their guns.
        [Test]
        public void LocalFight_AgainstASquadronOnlyEscortsAttackItAndTheRestAttackMoveToIt()
        {
            var escort = new FakeShip(Vector3.zero, 1);
            var frigate = new FakeShip(Vector3.right * 20f, 2);
            GameObject view = new GameObject("Bombers");
            try
            {
                var bombers = new FakeEntity(new FakeHealthModel(view.transform)
                    { Hull = 300f, Shields = 0f, ShipClass = ShipClass.Bomber }, TestPlayers.Human, 3);
                var defenders = new Dictionary<IEntity, ForceComposition> { [bombers] = CombatForce(300f, 30f) };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                EnemyStrategicContext context = Context(new IShipEntity[] { escort, frigate }, fleetTarget: bombers,
                    defenseTarget: bombers, localThreatTarget: bombers, targetForces: defenders);
                ((FakeEntity)context.Receivers[frigate]).PicksStrikecraft = false;

                executor.Execute(new EnemyStrategicDecision(state: EnemyStrategicState.EngageLocal,
                    committedShipCount: 2, reason: "test"), context);

                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Target, Is.SameAs(bombers));
                Assert.That(attack.Receivers.Select(receiver => receiver.Id), Is.EquivalentTo(new[] { escort.EntityId }));
                OrderCall attackMove = orders.Calls.Single(call => call.Action == UnitOrderAction.AttackMove);
                Assert.That(attackMove.Receivers.Select(receiver => receiver.Id),
                    Is.EquivalentTo(new[] { frigate.EntityId }));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // Battle 2026-12-05: station defense sent a Captor carrier cruiser after Mace Windu's Eta-2 (22 approach retries
        // in 52 s). Against a squadron near the station only escorts intercept; the rest hold defense points.
        [Test]
        public void DefendBase_AgainstASquadronOnlyEscortsIntercept()
        {
            var escort = new FakeShip(Vector3.zero, 1);
            var cruiser = new FakeShip(Vector3.right * 20f, 2);
            var stationView = new GameObject("Station");
            var bomberView = new GameObject("Bombers");
            try
            {
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), TestPlayers.Enemy, 3);
                var fighters = new FakeEntity(new FakeHealthModel(bomberView.transform)
                    { Hull = 300f, Shields = 0f, ShipClass = ShipClass.Fighter }, TestPlayers.Human, 4);
                bomberView.transform.position = Vector3.right * 600f;
                var defenders = new Dictionary<IEntity, ForceComposition> { [fighters] = CombatForce(300f, 30f) };
                // Both ships can hurt fighters, so without the escort rule both would intercept.
                var shipForces = new Dictionary<IShipEntity, ForceComposition>
                {
                    [escort] = CombatForce(100f, 10f, fighterDps: 10f),
                    [cruiser] = CombatForce(100f, 10f, fighterDps: 10f)
                };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                EnemyStrategicContext context = Context(new IShipEntity[] { escort, cruiser }, ownBase: station,
                    defenseTarget: fighters, shipForces: shipForces, targetForces: defenders);
                ((FakeEntity)context.Receivers[cruiser]).PicksStrikecraft = false;

                executor.Execute(new EnemyStrategicDecision("test", EnemyStrategicState.DefendBase, 2), context);

                long[] attackers = orders.Calls.Where(call => call.Action == UnitOrderAction.Attack)
                    .SelectMany(call => call.Receivers).Select(entity => entity.Id).ToArray();
                Assert.That(attackers, Is.EqualTo(new[] { escort.EntityId }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bomberView);
                UnityEngine.Object.DestroyImmediate(stationView);
            }
        }

        [TestCase(EnemyStrategicState.DefendBase)]
        [TestCase(EnemyStrategicState.EngageLocal)]
        public void EmergencyCombat_DoesNotWaitForOffensiveStrikeReadiness(EnemyStrategicState state)
        {
            var ship = new FakeShip(Vector3.zero, 1);
            GameObject view = new GameObject("Threat");
            try
            {
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 1000f, Shields = 0f },
                    TestPlayers.Human, 2);
                var defenders = new Dictionary<IEntity, ForceComposition> { [target] = CombatForce(1000f, 100f) };
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                EnemyStrategicContext context = Context(new IShipEntity[] { ship }, fleetTarget: target,
                    defenseTarget: target, localThreatTarget: target, targetForces: defenders);
                executor.Execute(new EnemyStrategicDecision(state: EnemyStrategicState.HuntFleet,
                    committedShipCount: 1, reason: "test"), context);
                Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Attack), Is.False);
                orders.Calls.Clear();

                executor.Execute(new EnemyStrategicDecision(state: state, committedShipCount: 1, reason: "test"),
                    context);

                OrderCall attack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(attack.Target, Is.SameAs(target));
                Assert.That(attack.Receivers.Single().Id, Is.EqualTo(ship.EntityId));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [Test]
        public void HuntFleet_PreservesSurvivorOffsetsAcrossDecisions()
        {
            FakeShip first = new FakeShip(id: 1, position: Vector3.zero);
            FakeShip second = new FakeShip(id: 2, position: Vector3.zero);
            FakeShip third = new FakeShip(id: 3, position: Vector3.zero);
            GameObject view = new GameObject("Target");
            FakeEntity target = new FakeEntity(id: 4, side: TestPlayers.Human,
                health: new FakeHealthModel(view.transform) { Hull = 900f, Shields = 0f });
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            try
            {
                executor.Execute(new EnemyStrategicDecision(
                    state: EnemyStrategicState.HuntFleet, committedShipCount: 3, reason: "test"),
                    Context(new IShipEntity[] { first, second, third }, target));
                OrderCall firstAttack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Vector3 secondOffset = firstAttack.Offsets[1];
                Vector3 thirdOffset = firstAttack.Offsets[2];
                orders.Calls.Clear();

                executor.Execute(new EnemyStrategicDecision(
                    state: EnemyStrategicState.HuntFleet, committedShipCount: 2, reason: "test"),
                    Context(new IShipEntity[] { second, third }, target));

                OrderCall secondAttack = orders.Calls.Single(call => call.Action == UnitOrderAction.Attack);
                Assert.That(secondAttack.Offsets[0], Is.EqualTo(secondOffset));
                Assert.That(secondAttack.Offsets[1], Is.EqualTo(thirdOffset));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [TestCase(1400f, UnitOrderAction.Attack)]
        [TestCase(2000f, UnitOrderAction.AttackMove)]
        public void DefendBase_InterceptsArrivedRetreaterOnlyWithinStationLeash(float distance, UnitOrderAction action)
        {
            FakeShip defender = new FakeShip(id: 1, position: Vector3.zero);
            FakeShip idle = new FakeShip(id: 2, position: Vector3.right);
            GameObject view = new GameObject("Station attacker");
            GameObject stationView = new GameObject("Station");
            FakeEntity station = new FakeEntity(id: 3, side: TestPlayers.Enemy,
                health: new FakeHealthModel(stationView.transform));
            FakeEntity attacker = new FakeEntity(id: 4, side: TestPlayers.Human,
                health: new FakeHealthModel(view.transform));
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            try
            {
                view.transform.position = Vector3.forward * distance;
                EnemyStrategicContext context = Context(new IShipEntity[] { defender, idle },
                    ownBase: station, defenseTarget: attacker);
                executor.Execute(new EnemyStrategicDecision(
                    state: EnemyStrategicState.RetreatValue, committedShipCount: 2, reason: "test"), context);
                orders.Calls.Clear();

                executor.Execute(new EnemyStrategicDecision(
                    state: EnemyStrategicState.DefendBase, committedShipCount: 1, reason: "test"), context);

                Assert.That(orders.Calls.Count, Is.EqualTo(1));
                Assert.That(orders.Calls[0].Action, Is.EqualTo(action));
                if (action == UnitOrderAction.Attack)
                {
                    Assert.That(orders.Calls[0].Target, Is.SameAs(attacker));
                }
                else
                {
                    Assert.That(orders.Calls[0].Point.magnitude, Is.LessThanOrEqualTo(station.NavigationRadius + 1500f));
                }

                Assert.That(orders.Calls[0].Receivers[0].Id, Is.EqualTo(defender.EntityId));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(view);
                UnityEngine.Object.DestroyImmediate(stationView);
            }
        }

        [Test]
        public void RetreatValue_IssuesRetreatForAssignedGroupWithoutOwnBase()
        {
            FakeOrderService orders = new FakeOrderService();
            new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(new EnemyStrategicDecision(
                state: EnemyStrategicState.RetreatValue, committedShipCount: 1, reason: "test"),
                Context(new IShipEntity[] { new FakeShip(id: 1, position: Vector3.zero),
                    new FakeShip(id: 2, position: Vector3.right) }));
            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Action, Is.EqualTo(UnitOrderAction.Retreat));
            Assert.That(orders.Calls[0].Receivers.Count, Is.EqualTo(2));
        }

        [Test]
        public void RetreatValue_DoesNotReissueRetreatToRetreatingShips()
        {
            FakeShip retreating = new FakeShip(id: 1, position: Vector3.zero)
                { CurrentOrder = UnitOrderType.Retreat };
            FakeShip fresh = new FakeShip(id: 2, position: Vector3.right);
            FakeOrderService orders = new FakeOrderService();

            new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(new EnemyStrategicDecision(
                state: EnemyStrategicState.RetreatValue, committedShipCount: 2, reason: "test"),
                Context(new IShipEntity[] { retreating, fresh }));

            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Receivers.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Receivers[0].Id, Is.EqualTo(fresh.EntityId));
        }

        [Test]
        public void RetreatValue_ArrivalDoesNotReissueUntilStrategyChanges()
        {
            FakeShip ship = new FakeShip(id: 1, position: Vector3.zero);
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            EnemyStrategicContext context = Context(new IShipEntity[] { ship });
            EnemyStrategicDecision retreat = new EnemyStrategicDecision(
                state: EnemyStrategicState.RetreatValue, committedShipCount: 1, reason: "test");
            executor.Execute(retreat, context);
            orders.Calls.Clear();
            executor.Execute(retreat, context);
            Assert.That(orders.Calls, Is.Empty);
            executor.Execute(new EnemyStrategicDecision(
                state: EnemyStrategicState.Hold, committedShipCount: 0, reason: "test"), context);
            executor.Execute(retreat, context);
            Assert.That(orders.Calls.Count, Is.EqualTo(1));
        }

        [Test]
        public void CaptureZone_ArrivalStaysAssignedAndReinforcementJoinsOneGroupOrder()
        {
            FakeShip ship = new FakeShip(id: 1, position: Vector3.zero);
            FakeShip reinforcement = new FakeShip(id: 2, position: Vector3.right);
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            EnemyStrategicDecision decision = new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 2, reason: "test");
            executor.Execute(decision, Context(new IShipEntity[] { ship }));
            ship.WorldPosition = new Vector3(55f, 0f, -55f);
            orders.Calls.Clear();

            executor.Execute(decision, Context(new IShipEntity[] { ship }));
            Assert.That(orders.Calls, Is.Empty);

            executor.Execute(decision, Context(new IShipEntity[] { ship, reinforcement }));
            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Receivers.Select(receiver => receiver.Id),
                Is.EquivalentTo(new[] { ship.EntityId, reinforcement.EntityId }));
        }

        [Test]
        public void CaptureZone_SameTargetSkipsShipsAlreadyAttackMoving()
        {
            FakeShip ship = new FakeShip(id: 1, position: Vector3.zero);
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            EnemyStrategicDecision decision = new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 1, reason: "test");
            executor.Execute(decision, Context(new IShipEntity[] { ship }));
            ship.CurrentOrder = UnitOrderType.AttackMove;
            orders.Calls.Clear();

            executor.Execute(decision, Context(new IShipEntity[] { ship }));

            Assert.That(orders.Calls, Is.Empty);
        }

        [Test]
        public void CaptureZone_StoppedOutsideObjectiveReissuesOneSharedGroupOrder()
        {
            FakeShip stopped = new FakeShip(id: 1, position: Vector3.zero);
            FakeShip engaging = new FakeShip(id: 2, position: Vector3.right);
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            EnemyStrategicDecision decision = new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 2, reason: "test");
            EnemyStrategicContext context = Context(new IShipEntity[] { stopped, engaging });
            executor.Execute(decision, context);
            engaging.CurrentOrder = UnitOrderType.AttackMove;
            orders.Calls.Clear();

            executor.Execute(decision, context);

            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(orders.Calls[0].Receivers.Select(receiver => receiver.Id),
                Is.EquivalentTo(new[] { stopped.EntityId, engaging.EntityId }));
        }

        [TestCase("relay-2", EnemyCaptureObjectiveType.ReinforcementZone, false)]
        [TestCase("relay-1", EnemyCaptureObjectiveType.Facility, false)]
        [TestCase("relay-1", EnemyCaptureObjectiveType.ReinforcementZone, true)]
        public void CaptureZone_ObjectiveIdentityOrOwnerChangeReassignsActiveShip(
            string id, EnemyCaptureObjectiveType kind, bool hostileOwner)
        {
            FakeShip ship = new FakeShip(id: 1, position: Vector3.zero);
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            EnemyStrategicDecision decision = new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 1, reason: "test");
            executor.Execute(decision, Context(new IShipEntity[] { ship }));
            ship.CurrentOrder = UnitOrderType.AttackMove;
            orders.Calls.Clear();
            EnemyCaptureObjective replacement = new EnemyCaptureObjective(id, kind,
                hostileOwner ? TestPlayers.Human : PlayerId.None, new Vector3(55f, 0f, -55f), 10f, 0f);

            executor.Execute(decision, Context(new IShipEntity[] { ship }, captureObjective: replacement));

            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Action, Is.EqualTo(UnitOrderAction.AttackMove));
        }

        [Test]
        public void CaptureZone_DistantCombatDiversionReturnsToObjective()
        {
            FakeShip ship = new FakeShip(id: 1, position: Vector3.zero);
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            EnemyStrategicDecision decision = new EnemyStrategicDecision(
                state: EnemyStrategicState.CaptureZone, committedShipCount: 1, reason: "test");
            executor.Execute(decision, Context(new IShipEntity[] { ship }));
            ship.CurrentOrder = UnitOrderType.AttackMove;
            ship.WorldPosition = Vector3.right * (FleetCohesion.RADIUS * 4f);
            orders.Calls.Clear();

            executor.Execute(decision, Context(new IShipEntity[] { ship }));

            // A diverted ship returns in combat posture, to the circle edge on its side, never by a blind Move.
            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(Vector3.Distance(orders.Calls[0].Point, new Vector3(55f, 0f, -55f)), Is.EqualTo(10f * 0.9f).Within(0.01f));
        }

        [Test]
        public void CaptureZone_StationaryAttackMoveIsOverriddenUntilInsideTheCircle()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var decision = new EnemyStrategicDecision("test", EnemyStrategicState.CaptureZone, 1);
            var context = Context(new IShipEntity[] { ship });
            executor.Execute(decision, context, now: 0f);
            ship.CurrentOrder = UnitOrderType.AttackMove;
            orders.Calls.Clear();

            executor.Execute(decision, context, now: 4f);
            Assert.That(orders.Calls, Is.Empty);
            executor.Execute(decision, context, now: 5f);
            Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.AttackMove));

            // A ship left in a plain Move outside the circle is put back into combat posture.
            ship.CurrentOrder = UnitOrderType.Move;
            orders.Calls.Clear();
            executor.Execute(decision, context, now: 6f);
            Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.AttackMove));
        }

        [Test]
        public void CaptureZone_AttacksBlockingMineBeforeMovingIntoItsSite()
        {
            var facility = new FakeEntity(new FakeHealthModel(null), TestPlayers.Human, 2) { IsMine = true };
            var ships = new IShipEntity[] { new FakeShip(Vector3.zero, 1) };
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var decision = new EnemyStrategicDecision("test", EnemyStrategicState.CaptureZone, 1);
            var blocked = new EnemyCaptureObjective("site:0", EnemyCaptureObjectiveType.Facility, TestPlayers.Human,
                Vector3.right * 50f, 10f, 100f, isMine: true, blockingFacilityId: facility.Id);

            executor.Execute(decision, Context(ships, captureObjective: blocked, captureBlockingFacility: facility));
            Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.Attack));
            Assert.That(orders.Calls.Single().Target, Is.SameAs(facility));

            orders.Calls.Clear();
            var clear = new EnemyCaptureObjective(blocked.Id, blocked.Kind, PlayerId.None,
                blocked.Position, blocked.Radius, 0f, isMine: true);
            executor.Execute(decision, Context(ships, captureObjective: clear));
            Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(orders.Calls.Single().Point, Is.EqualTo(clear.Position));
        }

        [Test]
        public void RetreatValue_ChangedAnchorRedirectsRetreatingShip()
        {
            FakeShip ship = new FakeShip(id: 1, position: Vector3.zero);
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            EnemyStrategicDecision decision = new EnemyStrategicDecision(
                state: EnemyStrategicState.RetreatValue, committedShipCount: 1, reason: "test");
            executor.Execute(decision, Context(new IShipEntity[] { ship }, retreatAnchor: Vector3.left * 100f));
            ship.CurrentOrder = UnitOrderType.Retreat;
            orders.Calls.Clear();
            Vector3 newAnchor = Vector3.forward * 200f;

            executor.Execute(decision, Context(new IShipEntity[] { ship }, retreatAnchor: newAnchor));

            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Action, Is.EqualTo(UnitOrderAction.Retreat));
            Assert.That(orders.Calls[0].Point, Is.EqualTo(newAnchor));
        }

        [Test]
        public void RetreatValue_NoSafeAnchorStopsTravelToLostHome()
        {
            FakeShip ship = new FakeShip(id: 1, position: Vector3.zero)
                { CurrentOrder = UnitOrderType.Retreat };
            FakeOrderService orders = new FakeOrderService();
            EnemyTaskForceExecutor executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);

            executor.Execute(new EnemyStrategicDecision(
                state: EnemyStrategicState.RetreatValue, committedShipCount: 1, reason: "test"),
                Context(new IShipEntity[] { ship }, hasSafeRetreat: false));

            Assert.That(orders.Calls.Count, Is.EqualTo(1));
            Assert.That(orders.Calls[0].Action, Is.EqualTo(UnitOrderAction.Stop));
        }

[TestCase(1196f, 800f, 100f, 600f, true)]
        [TestCase(1394f, 800f, 100f, 600f, true)]
        [TestCase(1501f, 800f, 100f, 600f, false)]
        [TestCase(500f, 800f, 100f, 0f, false)]
        public void StationPressure_UsesFootprintsAndWeaponReach(
            float distance, float stationRadius, float hostileRadius, float weaponRange, bool expected)
        {
            Assert.That(EnemyBaseThreatBuilder.CanThreatenStation(
                distance, stationRadius, hostileRadius, weaponRange), Is.EqualTo(expected));
        }

        [Test]
        public void OutmatchedGroupAtLegacySecondStation_AttacksWeakestShipInsteadOfLeaving()
        {
            var views = new List<GameObject>();
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(new RetreatObstacleProvider(), hazards, new OfflineSession(PlayerId.None),
                new BattleClock(null));
            var game = new BattleSession { Battle = SkirmishPreset.Default(TestGameDefaults.Load()) };
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                var intel = new TeamIntelRegistry();
                var zones = new WithdrawalZones();
                var pressure = new EnemyStationPressureTracker();
                var production = new WithdrawalProduction();
                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                var damage = new float[ForceComposition.ClassSlots];
                damage[(int)ShipClass.Capital] = 100f;
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
                profiles.Add(UnitTypeId.Ship(TestUnits.VENATOR), new UnitCombatProfile(ShipClass.Capital,
                    10000f, 0f, damage, damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));

                FakeEntity primary = AddEntity("Primary", 1, Vector3.zero, owner.Id);
                primary.IsUnit = false;
                primary.IsBase = true;
                FakeEntity front = AddEntity("Legacy second station", 2, Vector3.right * 3000f, owner.Id);
                front.IsUnit = false;
                front.IsBase = true;
                front.IsSecondStation = true;
                // W62: the station fights in the local rating; a nearly dead one keeps the group outmatched.
                ((FakeHealthModel)front.Status).Hull = 100f;
                FakeEntity receiver = AddEntity("Survivor", 3, Vector3.right * 2900f, owner.Id);
                ((FakeHealthModel)receiver.Status).Hull = 100f;
                var ships = new IShipEntity[] { new FakeShip(Vector3.right * 2900f, receiver.Id) };
                FakeEntity attacker = AddEntity("Closest attacker", 4, Vector3.right * 2950f, TestPlayers.Human);
                attacker.Target = front;
                attacker.WeaponRange = 200f;
                Report(attacker);
                FakeEntity weak = AddEntity("Weakest attacker", 5, Vector3.right * 3100f, TestPlayers.Human);
                ((FakeHealthModel)weak.Status).Hull = 500f;
                Report(weak);

                var snapshot = new AiWorldSnapshot(locator);
                var heldZones = new ZoneSource(roster);
                var recovery = new EnemyRecoveryAnchor(zones, heldZones, roster, locator,
                    null, null, intel, owner, production, pressure, snapshot);
                var builder = CreateContextBuilder(null, zones, Array.Empty<IEnemyCaptureObjectiveSource>(),
                    locator, game, roster, catalog, intel,
                    new VisionService(roster, false, () => 0f), owner, production, hazards,
                    heldZones, navigation, pressure, recovery, snapshot);
                Assert.That(builder.FleetSituation.AssessStation(ships), Is.False);
                EnemyStrategicContext context = builder.CreateGroupBuilder().Build(ships);
                Assert.That(context.OwnBase, Is.SameAs(primary));
                Assert.That(context.RetreatAnchor, Is.Null);
                Assert.That(context.LocalThreatTarget, Is.SameAs(weak));
                EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(context.Snapshot);
                Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));

                var orders = new FakeOrderService();
                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(decision, context);
                OrderCall attack = orders.Calls.Single();
                Assert.That(attack.Action, Is.EqualTo(UnitOrderAction.Attack));
                Assert.That(attack.Target, Is.SameAs(weak));
                Assert.That(attack.Receivers, Is.EqualTo(new IEntity[] { receiver }));

                FakeEntity AddEntity(string name, long id, Vector3 position, PlayerId player)
                {
                    var view = new GameObject(name);
                    views.Add(view);
                    view.transform.position = position;
                    var entity = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 10000f, Shields = 0f }, player, id);
                    locator.AddEntity(entity);
                    return entity;
                }

                void Report(FakeEntity entity)
                {
                    Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                    intel.Get(owner.Team).Report(new HostileSighting(entity.Id, entity.UnitTypeId, entity.Owner,
                        new FormationPoint(position.x, position.z), entity.Health().Hull, 0f, 1f, BattleClock.CurrentElapsed));
                }
            }
            finally
            {
                navigation.Dispose();
                foreach (GameObject view in views)
                {
                    UnityEngine.Object.DestroyImmediate(view);
                }
            }
        }

        // H1 (battles 20261210_165856, _171153): the must-spend hunt was fought under the hostile station's guns. The
        // snapshot marks a hunt target inside the hostile base target's gun reach (at least the base margin); one beyond
        // it is not marked. Battle 20261210_175810: 49 of 92 hunt points lay 1,000-1,500 from a station, beyond the margin.
        [TestCase(300f, 0f, true, TestName = "HuntTargetAtTheHostileBase_BesideTheStation_IsMarked")]
        [TestCase(2500f, 0f, false, TestName = "HuntTargetAtTheHostileBase_InOpenSpace_IsNotMarked")]
        [TestCase(1100f, 1200f, true, TestName = "HuntTargetAtTheHostileBase_BeyondTheMarginInsideTheGuns_IsMarked")]
        [TestCase(1100f, 1000f, false, TestName = "HuntTargetAtTheHostileBase_BeyondTheGuns_IsNotMarked")]
        public void HuntTargetAtTheHostileBase_MarksTheEnemyFleetAtBase(float distanceFromStation, float stationReach,
            bool atBase)
        {
            var views = new List<GameObject>();
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(new RetreatObstacleProvider(), hazards, new OfflineSession(PlayerId.None),
                new BattleClock(null));
            var game = new BattleSession { Battle = SkirmishPreset.Default(TestGameDefaults.Load()) };
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                var intel = new TeamIntelRegistry();
                var zones = new WithdrawalZones();
                var pressure = new EnemyStationPressureTracker();
                var production = new WithdrawalProduction();
                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                var damage = new float[ForceComposition.ClassSlots];
                damage[(int)ShipClass.Capital] = 100f;
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
                profiles.Add(UnitTypeId.Ship(TestUnits.VENATOR), new UnitCombatProfile(ShipClass.Capital,
                    10000f, 0f, damage, damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));

                FakeEntity ownBase = AddEntity("Own station", 1, Vector3.zero, owner.Id);
                ownBase.IsUnit = false;
                ownBase.IsBase = true;
                Vector3 hostileBasePosition = Vector3.right * 5000f;
                FakeEntity hostileBase = AddEntity("Hostile station", 2, hostileBasePosition, TestPlayers.Human);
                hostileBase.IsUnit = false;
                hostileBase.IsBase = true;
                // The fake station has no hull facade: its gun reach is its weapon range.
                hostileBase.WeaponRange = stationReach;
                FakeEntity ownShip = AddEntity("Own ship", 3, Vector3.right * 500f, owner.Id);
                var ships = new IShipEntity[] { new FakeShip(Vector3.right * 500f, ownShip.Id) };
                FakeEntity hostileShip = AddEntity("Hostile ship", 4,
                    hostileBasePosition + Vector3.left * distanceFromStation, TestPlayers.Human);
                Report(hostileShip);

                var snapshot = new AiWorldSnapshot(locator);
                var heldZones = new ZoneSource(roster);
                var recovery = new EnemyRecoveryAnchor(zones, heldZones, roster, locator,
                    null, null, intel, owner, production, pressure, snapshot);
                var builder = CreateContextBuilder(null, zones, Array.Empty<IEnemyCaptureObjectiveSource>(),
                    locator, game, roster, catalog, intel,
                    new VisionService(roster, false, () => 0f), owner, production, hazards,
                    heldZones, navigation, pressure, recovery, snapshot);
                EnemyStrategicContext context = builder.CreateGroupBuilder().Build(ships);

                Assert.That(context.EnemyFleetTarget, Is.SameAs(hostileShip));
                Assert.That(context.EnemyBaseTarget, Is.SameAs(hostileBase));
                Assert.That(context.Snapshot.EnemyFleetAtBase, Is.EqualTo(atBase));
                Assert.That(context.AssaultGate, Does.Contain($"fleetAtBase={atBase}"));

                FakeEntity AddEntity(string name, long id, Vector3 position, PlayerId player)
                {
                    var view = new GameObject(name);
                    views.Add(view);
                    view.transform.position = position;
                    var entity = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 10000f, Shields = 0f }, player, id);
                    locator.AddEntity(entity);
                    return entity;
                }

                void Report(FakeEntity entity)
                {
                    Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                    intel.Get(owner.Team).Report(new HostileSighting(entity.Id, entity.UnitTypeId, entity.Owner,
                        new FormationPoint(position.x, position.z), entity.Health().Hull, 0f, 1f, BattleClock.CurrentElapsed));
                }
            }
            finally
            {
                navigation.Dispose();
                foreach (GameObject view in views)
                {
                    UnityEngine.Object.DestroyImmediate(view);
                }
            }
        }

        [Test]
        public void CriticalStation_RecoveryKeepsLocalPressureAnchorInsteadOfMovingToARelay()
        {
            var view = new GameObject("Pressured primary station");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                view.transform.position = Vector3.right * 500f;
                var station = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 40f, Shields = 0f }, owner.Id, 10)
                    { IsBase = true, IsUnit = false, MaximumDurability = 100f };
                locator.AddEntity(station);
                var zones = new ZoneSource(roster, Vector3.right * 300f, Vector3.right * 2600f);
                foreach (ReinforcementZone zone in zones.Zones)
                {
                    zone.Restore(owner.Id, PlayerId.None, 0f, false);
                }

                var pressure = new EnemyStationPressureTracker();
                // Critical by time-to-loss (W36): a durability share alone no longer counts.
                pressure.Update(station.Id, 100f, 100f, 0f, visibleThreatId: 99);
                pressure.Update(station.Id, 40f, 100f, 1f, visibleThreatId: 99);
                var range = new Vector2Range();
                Type rangeType = range.GetType().BaseType;
                rangeType.GetField("<Min>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(range, Vector2.one * -3000f);
                rangeType.GetField("<Max>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(range, Vector2.one * 3000f);
                var map = new MapLayout(new Dictionary<PlayerId, Vector3> { { owner.Id, view.transform.position } },
                    Array.Empty<ZoneSpot>(), Array.Empty<SiteSpot>(), Array.Empty<MapLane>(), Array.Empty<AsteroidField>(),
                    range, Vector3.zero);
                var recovery = new EnemyRecoveryAnchor(new WithdrawalZones(), zones, roster, locator,
                    new BattleAreaService(roster), map, new TeamIntelRegistry(), owner, new WithdrawalProduction(),
                    pressure, new AiWorldSnapshot(locator));

                recovery.Update(Vector3.zero, 1f, false, true, 1f, (point, radius) => true);

                Assert.That(recovery.IsActive, Is.True);
                Assert.That(recovery.TryGetBuildAnchor(out Vector3 anchor), Is.True);
                Assert.That(anchor, Is.EqualTo(view.transform.position));

                recovery.Update(Vector3.left * 1600f, 1f, false, true, 2f, (point, radius) => true);
                Assert.That(recovery.TryGetBuildAnchor(out _), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(view);
            }
        }

        [Test]
        public void GuardSite_RepairsAnIdleShipsOrderOutsideTheGuardArea()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            Vector3 guard = Vector3.right * (FleetCohesion.RADIUS + 100f);
            EnemyStrategicContext context = Context(new[] { ship }, guardPosition: guard);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var decision = new EnemyStrategicDecision("Guard a held zone", EnemyStrategicState.GuardSite, 1);

            executor.Execute(decision, context);
            ship.CurrentOrder = UnitOrderType.AttackMove;
            executor.Execute(decision, context);
            Assert.That(orders.Calls.Single().Point, Is.EqualTo(guard));

            ship.CurrentOrder = UnitOrderType.None;
            executor.Execute(decision, context);
            Assert.That(orders.Calls.Count, Is.EqualTo(2));
            Assert.That(orders.Calls[1].Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(orders.Calls[1].Point, Is.EqualTo(guard));

            ship.WorldPosition = guard;
            executor.Execute(decision, context);
            Assert.That(orders.Calls.Count, Is.EqualTo(2));
        }

        // W55: Hold sends ships to the group's gather point and keeps them there; never order None away from it.
        [Test]
        public void Hold_AttackMovesToTheGatherPointAndNeverStopsAwayFromIt()
        {
            var away = new FakeShip(Vector3.zero, 1) { CurrentOrder = UnitOrderType.Move };
            var idle = new FakeShip(Vector3.right * 100f, 2);
            Vector3 gather = Vector3.forward * (FleetCohesion.RADIUS * 4f);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var hold = new EnemyStrategicDecision("test", EnemyStrategicState.Hold, 0);
            EnemyStrategicContext context = Context(new IShipEntity[] { away, idle }, guardPosition: gather);

            executor.Execute(hold, context);

            Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Stop), Is.False);
            OrderCall move = orders.Calls.Single();
            Assert.That(move.Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(move.Point, Is.EqualTo(gather));
            Assert.That(move.Receivers.Select(receiver => receiver.Id),
                Is.EquivalentTo(new[] { away.EntityId, idle.EntityId }));
            Assert.That(executor.HoldsAtGatherPoint, Is.True, "Ships on the hold order leave the spawn zone themselves.");

            away.WorldPosition = gather;
            away.CurrentOrder = UnitOrderType.None;
            idle.CurrentOrder = UnitOrderType.AttackMove;
            orders.Calls.Clear();
            executor.Execute(hold, context);
            Assert.That(orders.Calls, Is.Empty, "Arrived or on the way: nothing is sent again.");
        }

        // Battle 20261222_182615: hold orders flew straight past a hostile fleet; only a transfer went round it.
        [Test]
        public void Hold_FliesTheDetourWaypointFirst_KeepsIt_AndEachShipGoesOnWithoutWaiting()
        {
            var first = new FakeShip(Vector3.zero, 1);
            var second = new FakeShip(Vector3.left * 100f, 2);
            Vector3 gather = Vector3.right * (FleetCohesion.RADIUS * 6f);
            Vector3 via = gather * 0.5f + Vector3.forward * (FleetCohesion.RADIUS * 3f);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var hold = new EnemyStrategicDecision("test", EnemyStrategicState.Hold, 0);
            EnemyStrategicContext context = Context(new IShipEntity[] { first, second }, guardPosition: gather);
            int picks = 0;
            context.RouteVia = (from, to) => { picks++; return via; };

            executor.Execute(hold, context);
            OrderCall detour = orders.Calls.Single();
            Assert.That(detour.Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(detour.Point, Is.EqualTo(via));
            Assert.That(detour.Receivers.Count, Is.EqualTo(2));

            first.CurrentOrder = UnitOrderType.AttackMove;
            second.CurrentOrder = UnitOrderType.AttackMove;
            context.RouteVia = (from, to) => { picks++; return -via; };
            executor.Execute(hold, context);
            Assert.That(orders.Calls.Count, Is.EqualTo(1), "The waypoint is kept while the ships fly to it.");

            first.WorldPosition = via;
            executor.Execute(hold, context);
            Assert.That(orders.Calls.Count, Is.EqualTo(2));
            Assert.That(orders.Calls[1].Point, Is.EqualTo(gather));
            Assert.That(orders.Calls[1].Receivers.Single().Id, Is.EqualTo(first.EntityId),
                "The ship at the waypoint goes on; the other one still flies to it.");

            first.WorldPosition = Vector3.Lerp(via, gather, 0.5f);
            executor.Execute(hold, context);
            Assert.That(orders.Calls.Count, Is.EqualTo(2), "A passed waypoint is not flown again.");
            Assert.That(picks, Is.EqualTo(1));
        }

        [Test]
        public void Strike_GoesRoundAHostileFleetFirst_ThenAttacksFromTheWaypoint()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            GameObject view = new GameObject("Target");
            try
            {
                view.transform.position = Vector3.right * (FleetCohesion.RADIUS * 6f);
                Vector3 via = view.transform.position * 0.5f + Vector3.forward * (FleetCohesion.RADIUS * 3f);
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var orders = new FakeOrderService();
                var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
                var hunt = new EnemyStrategicDecision("test", EnemyStrategicState.HuntFleet, 1);
                EnemyStrategicContext context = Context(new IShipEntity[] { ship }, target);
                context.RouteVia = (from, to) => via;

                executor.Execute(hunt, context);
                OrderCall detour = orders.Calls.Single();
                Assert.That(detour.Action, Is.EqualTo(UnitOrderAction.AttackMove));
                Assert.That(detour.Point, Is.EqualTo(via));

                var receiver = (FakeEntity)context.Receivers[ship];
                ship.CurrentOrder = receiver.CurrentOrder = UnitOrderType.AttackMove;
                context.RouteVia = (from, to) => -via;
                executor.Execute(hunt, context);
                Assert.That(orders.Calls.Count, Is.EqualTo(1), "The waypoint is kept while the group flies to it.");

                ship.WorldPosition = via;
                ship.CurrentOrder = receiver.CurrentOrder = UnitOrderType.None;
                context.RouteVia = (from, to) => to;
                executor.Execute(hunt, context);
                Assert.That(orders.Calls.Count, Is.EqualTo(2));
                Assert.That(orders.Calls[1].Action, Is.EqualTo(UnitOrderAction.Attack));
                Assert.That(orders.Calls[1].Target, Is.SameAs(target));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        [Test]
        public void Strike_OnTheLocalFightsTarget_TakesNoDetour()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            GameObject view = new GameObject("Target");
            try
            {
                var target = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 3);
                var orders = new FakeOrderService();
                EnemyStrategicContext context = Context(new IShipEntity[] { ship }, target, localThreatTarget: target);
                context.RouteVia = (from, to) => Vector3.forward * (FleetCohesion.RADIUS * 3f);

                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Execute(
                    new EnemyStrategicDecision("test", EnemyStrategicState.HuntFleet, 1), context);

                Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.Attack));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

        // An even fleet on the line is not above the retreat advantage's danger mark, but the group cannot beat it.
        [Test]
        public void RouteVia_GoesRoundAnEvenFleet_AndStraightWhenShortOrOpen()
        {
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var intel = new TeamIntelRegistry();
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(new RetreatObstacleProvider(), hazards,
                new OfflineSession(PlayerId.None), new BattleClock(null));
            try
            {
                UnitCombatProfileCatalog catalog = VenatorCatalog();
                UnitTypeId type = UnitTypeId.Ship(TestUnits.VENATOR);
                UnitCombatProfile profile = catalog.Get(type);
                EnemyStrategicContextBuilder builder = CreateContextBuilder(null, null,
                    Array.Empty<IEnemyCaptureObjectiveSource>(), new EntityLocator(), null, roster, catalog, intel,
                    new VisionService(roster, false, () => 0f), owner, null, hazards, null, navigation,
                    new EnemyStationPressureTracker(), null);
                builder.Group.GroupScoped = true;
                builder.Group.OwnForce.AddNew(profile, false);
                Vector3 far = Vector3.right * (EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS * 6f);
                Vector3 near = Vector3.right * EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
                RefreshTeamPicture(builder, 0f);
                Assert.That(builder.RouteSafety.RouteVia(Vector3.zero, far), Is.EqualTo(far), "An open line.");

                Vector3 middle = far * 0.5f;
                intel.Get(owner.Team).Report(new HostileSighting(10, type, TestPlayers.Human,
                    new FormationPoint(middle.x, middle.z), profile.Hull, profile.Shields, 1f, 0f));
                RefreshTeamPicture(builder, 0f);
                Vector3 via = builder.RouteSafety.RouteVia(Vector3.zero, far);

                Assert.That(via, Is.Not.EqualTo(far));
                Assert.That(Vector3.Distance(via, middle),
                    Is.GreaterThan(EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS));
                Assert.That(builder.RouteSafety.RouteVia(Vector3.zero, near), Is.EqualTo(near), "A short leg.");
            }
            finally { navigation.Dispose(); }
        }

        // W55: a main force that rallies heads for its gather point around its anchor instead of stopping in place.
        [Test]
        public void Rally_AnchorHeadsForTheGatherPointInsteadOfStopping()
        {
            var anchor = new FakeShip(Vector3.zero, 1) { CurrentOrder = UnitOrderType.Move };
            var mate = new FakeShip(Vector3.right * 50f, 2);
            var straggler = new FakeShip(Vector3.right * (FleetCohesion.RADIUS * 4f), 3);
            Vector3 gather = Vector3.forward * (FleetCohesion.RADIUS * 3f);
            var orders = new FakeOrderService();

            new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance).Rally(Context(new IShipEntity[] { anchor, mate, straggler },
                guardPosition: gather));

            Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Stop), Is.False);
            OrderCall lead = orders.Calls.Single(call => call.Action == UnitOrderAction.AttackMove);
            Assert.That(lead.Point, Is.EqualTo(gather));
            Assert.That(lead.Receivers.Single().Id, Is.EqualTo(anchor.EntityId));
            Assert.That(orders.Calls.Where(call => call.Action == UnitOrderAction.Guard)
                    .SelectMany(call => call.Receivers).Select(receiver => receiver.Id),
                Is.EquivalentTo(new[] { mate.EntityId, straggler.EntityId }), "The rest gathers on the anchor.");
        }

        // P4 (user 2026-12-09): the main force gathers on its flagship: the flagship heads for the gather point and every
        // other ship guards it, also when the other ships stand together elsewhere.
        [Test]
        public void Rally_FlagshipIsTheAnchor_TheOthersGatherOnIt()
        {
            var first = new FakeShip(Vector3.zero, 1);
            var second = new FakeShip(Vector3.right * 50f, 2);
            var flagship = new FakeShip(Vector3.right * (FleetCohesion.RADIUS * 4f), 3);
            Vector3 gather = Vector3.forward * (FleetCohesion.RADIUS * 3f);
            var orders = new FakeOrderService();

            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            executor.SetLeader(flagship);
            executor.Rally(Context(new IShipEntity[] { first, second, flagship }, guardPosition: gather));

            OrderCall lead = orders.Calls.Single(call => call.Action == UnitOrderAction.AttackMove);
            Assert.That(lead.Point, Is.EqualTo(gather));
            Assert.That(lead.Receivers.Single().Id, Is.EqualTo(flagship.EntityId));
            List<OrderCall> guards = orders.Calls.Where(call => call.Action == UnitOrderAction.Guard).ToList();
            Assert.That(guards.SelectMany(call => call.Receivers).Select(receiver => receiver.Id),
                Is.EquivalentTo(new[] { first.EntityId, second.EntityId }));
            Assert.That(guards.Select(call => call.Target.Id), Is.All.EqualTo(flagship.EntityId));
        }

        // P4: an offensive start waits while the flagship is away from the group and ends when it arrives.
        [Test]
        public void FlagshipWait_HoldsAnOffensiveStart_UntilTheFlagshipArrives()
        {
            var first = new FakeShip(Vector3.zero, 1);
            var second = new FakeShip(Vector3.right * 50f, 2);
            var flagship = new FakeShip(Vector3.right * (FleetCohesion.RADIUS * 4f), 3);
            IShipEntity[] ships = { first, second, flagship };
            var wait = new EnemyFlagshipWait();

            Assert.That(wait.Holds(startsOffense: true, exempt: false, ships, flagship, now: 0f), Is.True);
            Assert.That(wait.Started, Is.True);
            Assert.That(wait.Holds(true, false, ships, flagship, 10f), Is.True);
            Assert.That(wait.Started, Is.False, "One start row per wait.");
            Assert.That(wait.Holds(startsOffense: false, exempt: false, ships, flagship, 11f), Is.False,
                "Only an offensive start waits.");

            flagship.WorldPosition = Vector3.right * 100f;
            wait.Holds(true, false, ships, flagship, 12f);
            Assert.That(wait.Holds(true, false, ships, flagship, 20f), Is.False);

            flagship.WorldPosition = Vector3.right * (FleetCohesion.RADIUS * 4f);
            Assert.That(wait.Holds(true, false, ships, flagship, 21f), Is.True);
            flagship.WorldPosition = Vector3.right * 100f;
            Assert.That(wait.Holds(true, false, ships, flagship, 22f), Is.False);
            Assert.That(wait.EndReason, Is.EqualTo(EnemyFlagshipWait.END_ARRIVED));
        }

        // P4 rule 8: the wait is bounded; after FLAGSHIP_WAIT_SECONDS the force goes and the flagship follows.
        [Test]
        public void FlagshipWait_EndsOnTimeout_AndDoesNotHoldAgainForTheSameAbsence()
        {
            var first = new FakeShip(Vector3.zero, 1);
            var flagship = new FakeShip(Vector3.right * (FleetCohesion.RADIUS * 4f), 2);
            IShipEntity[] ships = { first, flagship };
            var wait = new EnemyFlagshipWait();

            Assert.That(wait.Holds(true, false, ships, flagship, 0f), Is.True);
            Assert.That(wait.Holds(true, false, ships, flagship, EnemyFlagshipWait.FLAGSHIP_WAIT_SECONDS - 1f), Is.True);
            Assert.That(wait.Holds(true, false, ships, flagship, EnemyFlagshipWait.FLAGSHIP_WAIT_SECONDS), Is.False);
            Assert.That(wait.EndReason, Is.EqualTo(EnemyFlagshipWait.END_TIMEOUT));
            Assert.That(wait.Holds(true, false, ships, flagship, EnemyFlagshipWait.FLAGSHIP_WAIT_SECONDS * 2f),
                Is.False);
        }

        // P4: station defense (pressure or a critical station) and a force without a landed flagship never wait.
        [Test]
        public void FlagshipWait_NeverHoldsUnderStationDefense_OrWithoutAFlagship()
        {
            var first = new FakeShip(Vector3.zero, 1);
            var flagship = new FakeShip(Vector3.right * (FleetCohesion.RADIUS * 4f), 2);
            IShipEntity[] ships = { first, flagship };
            var wait = new EnemyFlagshipWait();

            Assert.That(wait.Holds(true, exempt: true, ships, flagship, 0f), Is.False);
            Assert.That(wait.Holds(true, false, new IShipEntity[] { first }, flagship: null, 1f), Is.False);
        }

        // W49: a state change that sends ships to the point they already hold keeps them; a new point re-orders them.
        [Test]
        public void StateChange_ToTheSamePoint_KeepsArrivedShipsInPlace()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            Vector3 gather = Vector3.right * (FleetCohesion.RADIUS * 3f);
            Vector3 nearby = gather + Vector3.forward * (EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE * 0.5f);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            executor.Execute(new EnemyStrategicDecision("test", EnemyStrategicState.Hold, 0),
                Context(new IShipEntity[] { ship }, guardPosition: gather));
            Assert.That(orders.Calls.Single().Point, Is.EqualTo(gather));
            ship.WorldPosition = gather;
            orders.Calls.Clear();

            executor.Execute(new EnemyStrategicDecision("test", EnemyStrategicState.GuardSite, 1),
                Context(new IShipEntity[] { ship }, guardPosition: nearby));
            Assert.That(orders.Calls, Is.Empty, "The arrived ship keeps its place when the state changes.");

            executor.Execute(new EnemyStrategicDecision("test", EnemyStrategicState.CaptureZone, 1),
                Context(new IShipEntity[] { ship }));
            orders.Calls.Clear();
            executor.Execute(new EnemyStrategicDecision("test", EnemyStrategicState.GuardSite, 1),
                Context(new IShipEntity[] { ship }, guardPosition: gather));
            Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.AttackMove),
                "After an order elsewhere the ship is placed afresh.");
        }

        // Hit-and-run: the strike ships attack the cycle's target; the other ships keep the state's orders.
        [Test]
        public void StrikeCycle_Strike_StrikersAttackTheTargetAndTheRestKeepTheStateOrders()
        {
            using var scene = new StrikeScene();
            var executor = new EnemyTaskForceExecutor(scene.Orders, UnlimitedFocusFireSlots.Instance);

            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Strike));

            OrderCall strike = scene.Orders.Calls.Single(call => call.Action == UnitOrderAction.Attack &&
                call.Target == scene.Capital);
            Assert.That(strike.Receivers.Select(entity => entity.Id), Is.EquivalentTo(scene.StrikerIds));
            OrderCall state = scene.Orders.Calls.Single(call => call.Action == UnitOrderAction.Attack &&
                call.Target == scene.Escort);
            Assert.That(state.Receivers.Select(entity => entity.Id), Is.EqualTo(new[] { scene.Rest.EntityId }));
        }

        [Test]
        public void StrikeCycle_PullBack_RetreatsTheStrikersOnceToTheSafePoint()
        {
            using var scene = new StrikeScene();
            var executor = new EnemyTaskForceExecutor(scene.Orders, UnlimitedFocusFireSlots.Instance);
            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Strike));
            scene.Orders.Calls.Clear();

            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.PullBack));

            OrderCall retreat = scene.Orders.Calls.Single(call => call.Action == UnitOrderAction.Retreat);
            Assert.That(retreat.Receivers.Select(entity => entity.Id), Is.EquivalentTo(scene.StrikerIds));
            Assert.That(retreat.Point, Is.EqualTo(scene.SafePoint));

            foreach (FakeShip striker in scene.Strikers)
            {
                striker.CurrentOrder = UnitOrderType.Retreat;
            }

            scene.Orders.Calls.Clear();
            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.PullBack));
            Assert.That(scene.Orders.Calls.Any(call => call.Action == UnitOrderAction.Retreat), Is.False,
                "The retreat order is not sent again every decision.");
        }

        [Test]
        public void StrikeCycle_Recover_LeavesTheStrikersWaitingAtTheSafePoint()
        {
            using var scene = new StrikeScene();
            var executor = new EnemyTaskForceExecutor(scene.Orders, UnlimitedFocusFireSlots.Instance);
            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.PullBack));
            scene.Orders.Calls.Clear();

            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Recover));

            Assert.That(scene.OrderedStrikerIds(), Is.Empty);
        }

        // G3: no state path orders a strike ship while the cycle runs.
        [TestCase(EnemyStrategicState.EngageLocal)]
        [TestCase(EnemyStrategicState.HuntFleet)]
        [TestCase(EnemyStrategicState.DefendBase)]
        public void StrikeCycle_NoStatePathOrdersAStriker(EnemyStrategicState state)
        {
            using var scene = new StrikeScene();
            var executor = new EnemyTaskForceExecutor(scene.Orders, UnlimitedFocusFireSlots.Instance);

            executor.Execute(scene.Decision(state), scene.Context(state, EnemyStrikePhase.Recover));

            Assert.That(scene.OrderedStrikerIds(), Is.Empty);
            Assert.That(scene.Orders.Calls.SelectMany(call => call.Receivers).Select(entity => entity.Id),
                Does.Contain(scene.Rest.EntityId), "The ship outside the strike group keeps the state's orders.");
        }

        [Test]
        public void StrikeCycle_AfterAPullBack_TheNextStrikeAttacksAgain()
        {
            using var scene = new StrikeScene();
            var executor = new EnemyTaskForceExecutor(scene.Orders, UnlimitedFocusFireSlots.Instance);
            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Strike));
            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.PullBack));
            scene.Orders.Calls.Clear();

            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Strike));

            OrderCall strike = scene.Orders.Calls.Single(call => call.Action == UnitOrderAction.Attack &&
                call.Target == scene.Capital);
            Assert.That(strike.Receivers.Select(entity => entity.Id), Is.EquivalentTo(scene.StrikerIds));
        }

        [Test]
        public void StrikeCycle_Ended_FormerStrikersGetTheStateOrdersAgain()
        {
            using var scene = new StrikeScene();
            var executor = new EnemyTaskForceExecutor(scene.Orders, UnlimitedFocusFireSlots.Instance);
            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.PullBack));
            scene.Orders.Calls.Clear();

            executor.Execute(scene.Decision(EnemyStrategicState.EngageLocal),
                scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle));

            Assert.That(scene.Orders.Calls.Any(call => call.Action == UnitOrderAction.Retreat), Is.False);
            Assert.That(scene.Orders.Calls.Where(call => call.Action == UnitOrderAction.Attack && call.Target == scene.Escort)
                    .SelectMany(call => call.Receivers).Select(entity => entity.Id),
                Is.SupersetOf(scene.StrikerIds));
        }

        [Test]
        public void StrikeCycle_Assessor_StartsAndHandsTheStrikersToTheCycle()
        {
            using var scene = new StrikeScene();
            var assessor = new EnemyStrikeCycleAssessor(scene.Situation, UnlimitedFocusFireSlots.Instance,
                StrikeScene.TUNING);
            EnemyStrategicContext context = scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle);

            assessor.Update(context, isInFight: true, now: 0f, flagship: null);
            assessor.Apply(context);

            Assert.That(assessor.Phase, Is.EqualTo(EnemyStrikePhase.Strike));
            Assert.That(assessor.Target, Is.EqualTo(scene.Capital));
            Assert.That(assessor.SafePoint, Is.EqualTo(scene.SafePoint));
            Assert.That(context.Strikers.Count, Is.GreaterThanOrEqualTo(EnemyStrikeGroupRules.MINIMUM_STRIKERS));
            Assert.That(context.Ships.Intersect(context.Strikers), Is.Empty);
            Assert.That(context.Ships.Count + context.Strikers.Count, Is.EqualTo(context.Receivers.Count),
                "Every group ship is either a striker or under the state's orders.");
        }

        [Test]
        public void StrikeCycle_Assessor_NotInAFight_StaysIdleAndKeepsEveryShipUnderTheState()
        {
            using var scene = new StrikeScene();
            var assessor = new EnemyStrikeCycleAssessor(scene.Situation, UnlimitedFocusFireSlots.Instance,
                StrikeScene.TUNING);
            EnemyStrategicContext context = scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle);

            assessor.Update(context, isInFight: false, now: 0f, flagship: null);
            assessor.Apply(context);

            Assert.That(assessor.Phase, Is.EqualTo(EnemyStrikePhase.Idle));
            Assert.That(context.Strikers, Is.Empty);
            Assert.That(context.Ships.Count, Is.EqualTo(context.Receivers.Count));
        }

        // P4: the flagship leads the main force; the hit-and-run cycle never picks it as a striker. In this scene all
        // three ships strike without a flagship; with one, the flagship would stay behind alone and could not outlast
        // the strike, so the existing left-behind rule keeps the cycle idle instead of stranding it.
        [Test]
        public void StrikeCycle_Assessor_NeverPicksTheFlagshipAsAStriker()
        {
            using var scene = new StrikeScene();
            FakeShip flagship = scene.Strikers[0];
            var withoutFlagship = new EnemyStrikeCycleAssessor(scene.Situation, UnlimitedFocusFireSlots.Instance,
                StrikeScene.TUNING);
            var withFlagship = new EnemyStrikeCycleAssessor(scene.Situation, UnlimitedFocusFireSlots.Instance,
                StrikeScene.TUNING);

            withoutFlagship.Update(scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle),
                isInFight: true, now: 0f, flagship: null);
            withFlagship.Update(scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle),
                isInFight: true, now: 0f, flagship: flagship);

            Assert.That(withoutFlagship.Phase, Is.EqualTo(EnemyStrikePhase.Strike));
            Assert.That(withoutFlagship.Strikers, Has.Member(flagship), "Without a flagship every ship may strike.");
            Assert.That(withFlagship.Strikers, Has.No.Member(flagship));
            Assert.That(withFlagship.Phase, Is.EqualTo(EnemyStrikePhase.Idle));
            Assert.That(withFlagship.Reason, Is.EqualTo("leftBehind"), "The flagship is never stranded alone either.");
        }

        // Strike membership and the safe point are frozen from the pull-back until the next strike.
        [Test]
        public void StrikeCycle_Assessor_PullBackFreezesTheStrikeGroupAndTheSafePoint()
        {
            using var scene = new StrikeScene();
            var assessor = new EnemyStrikeCycleAssessor(scene.Situation, UnlimitedFocusFireSlots.Instance,
                StrikeScene.TUNING);
            assessor.Update(scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle), true, 0f, null);
            IShipEntity[] strikers = assessor.Strikers.ToArray();

            scene.ShieldFraction = 0f;
            assessor.Update(scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle), true,
                StrikeScene.TUNING.MinPhaseSeconds, null);
            Assert.That(assessor.Phase, Is.EqualTo(EnemyStrikePhase.PullBack));

            // A new ship that out-damages every striker would join a strike group that is still being picked.
            scene.Situation.Point = scene.SafePoint + Vector3.right * 5000f;
            var joined = new FakeShip(Vector3.zero, 99);
            assessor.Update(scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle, joined), true,
                StrikeScene.TUNING.MinPhaseSeconds + 1f, null);

            Assert.That(assessor.Strikers, Is.EqualTo(strikers));
            Assert.That(assessor.SafePoint, Is.EqualTo(scene.SafePoint));
        }

        // G8: a strike ship lost in the cycle asks for one reinforcement at the safe point.
        [Test]
        public void StrikeCycle_LostStriker_AsksForAReinforcementDropAtTheSafePoint()
        {
            using var scene = new StrikeScene();
            var assessor = new EnemyStrikeCycleAssessor(scene.Situation, UnlimitedFocusFireSlots.Instance,
                StrikeScene.TUNING);
            EnemyStrategicContext first = scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle);
            assessor.Update(first, true, 0f, null);
            Assert.That(assessor.TryTakeLostStriker(out _), Is.False, "No striker lost yet.");
            var lost = (FakeShip)assessor.Strikers[0];
            ((FakeHealthModel)first.Receivers[lost].Status).IsDestroyed = true;

            EnemyStrategicContext second = scene.Context(EnemyStrategicState.EngageLocal, EnemyStrikePhase.Idle,
                without: lost);
            assessor.Update(second, true, 1f, null);

            var group = new EnemyShipTaskGroup(1, null, new EnemyStrategicDecisionModel(),
                new EnemyTaskForceExecutor(scene.Orders, UnlimitedFocusFireSlots.Instance), assessor);
            typeof(EnemyShipTaskGroup).GetField("<Context>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(group, second);
            Assert.That(group.TryRequestReinforcementDrop(0f, out Vector3 drop), Is.True);
            Assert.That(drop, Is.EqualTo(scene.SafePoint));
            Assert.That(group.TryRequestReinforcementDrop(EnemyShipTaskGroup.DROP_REQUEST_INTERVAL, out _), Is.False,
                "One drop per lost striker.");
        }

        // W47: a garrison kept on an owned zone with no site left guards the zone center: attack-move there, never
        // order None away from it, and arrived ships stay.
        [Test]
        public void Garrison_GuardsTheOwnedZoneAndNeverGetsOrderNone()
        {
            var kept = new FakeShip(Vector3.right * (FleetCohesion.RADIUS * 3f), 1) { CurrentOrder = UnitOrderType.Move };
            var arrived = new FakeShip(Vector3.zero, 2);
            Vector3 center = Vector3.zero;
            EnemyStrategicContext context = Context(new IShipEntity[] { kept, arrived }, guardPosition: center);
            context.IsZoneForce = true;
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var guard = new EnemyStrategicDecision("Garrison", EnemyStrategicState.GuardSite, 2);

            executor.Execute(guard, context);
            Assert.That(orders.Calls.Any(call => call.Action == UnitOrderAction.Stop), Is.False);
            Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(orders.Calls.Single().Point, Is.EqualTo(center));

            kept.CurrentOrder = UnitOrderType.AttackMove;
            orders.Calls.Clear();
            executor.Execute(guard, context);
            Assert.That(orders.Calls, Is.Empty, "The garrison holds; nobody is re-sent or stopped.");
        }

        // Plan Step 4b (D7): a zone group dying fast raises no fleet emergency; the main force does. The zone group has
        // no context builder: the watch must not even read its time-to-loss.
        [Test]
        public void FleetEmergency_OnlyTheMainForceRaisesIt()
        {
            EnemyFleetLossWatch watch = CreateFleetLossWatch();
            var zoneGroup = new EnemyShipTaskGroup(2, null, null, null, null);
            zoneGroup.Ships.Add(new FakeShip(Vector3.zero, 1));

            for (float now = 0f; now <= 2f * EnemyFleetLossWatch.EMERGENCY_HOLD_SECONDS; now += 5f)
            {
                watch.BeginCycle();
                watch.Note(zoneGroup);
                watch.FinishCycle(now);
            }

            Assert.That(watch.TryGet(false, out _, out _), Is.False, "A zone group's loss raises no emergency.");

            for (float now = 100f; now <= 100f + EnemyFleetLossWatch.EMERGENCY_HOLD_SECONDS; now += 5f)
            {
                watch.BeginCycle();
                watch.NoteMainForce(10f, WEAKER_FLEET, Vector3.one);
                watch.FinishCycle(now);
            }

            Assert.That(watch.TryGet(false, out float timeToLoss, out Vector3 point), Is.True);
            Assert.That(timeToLoss, Is.EqualTo(10f));
            Assert.That(point, Is.EqualTo(Vector3.one));
        }

        // Plan Step 4b (rule 8): the emergency turns on only after the main force's loss held for the hold time, and off
        // only after it was clear as long; a shorter flicker changes nothing in either direction.
        [Test]
        public void FleetEmergency_SwitchesOnlyAfterTheHold()
        {
            const float HOLD = EnemyFleetLossWatch.EMERGENCY_HOLD_SECONDS;
            EnemyFleetLossWatch watch = CreateFleetLossWatch();

            Cycle(watch, 0f, dying: true);
            Cycle(watch, HOLD - 1f, dying: true);
            Assert.That(watch.TryGet(false, out _, out _), Is.False, "Dying shorter than the hold: still off.");
            Cycle(watch, HOLD - 0.5f, dying: false);
            Cycle(watch, HOLD + 1f, dying: true);
            Cycle(watch, 2f * HOLD, dying: true);
            Assert.That(watch.TryGet(false, out _, out _), Is.False, "The flicker restarted the hold.");
            Cycle(watch, 2f * HOLD + 1f, dying: true);
            Assert.That(watch.TryGet(false, out float heldTimeToLoss, out _), Is.True, "Dying for the hold: on.");

            Cycle(watch, 2f * HOLD + 2f, dying: false);
            Cycle(watch, 3f * HOLD, dying: false);
            Assert.That(watch.TryGet(false, out float offHoldTimeToLoss, out _), Is.True, "Clear shorter than the hold.");
            Assert.That(offHoldTimeToLoss, Is.EqualTo(heldTimeToLoss), "Readers keep the dying fleet's time-to-loss.");
            Cycle(watch, 3f * HOLD + 1f, dying: true);
            Cycle(watch, 3f * HOLD + 2f, dying: false);
            Cycle(watch, 4f * HOLD + 1f, dying: false);
            Assert.That(watch.TryGet(false, out _, out _), Is.True, "The flicker restarted the clear hold.");
            Cycle(watch, 4f * HOLD + 2f, dying: false);
            Assert.That(watch.TryGet(false, out _, out _), Is.False, "Clear for the hold: off.");
            Assert.That(watch.TryGet(true, out _, out _), Is.False, "Station pressure covers it.");
        }

        private static EnemyFleetLossWatch CreateFleetLossWatch() =>
            new EnemyFleetLossWatch(TestHitAndRunSettings.Create(fleetEmergencySeconds: 60f),
                TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy));

        private const float WEAKER_FLEET = 0.7f;
        private const float STRONGER_FLEET = 1.5f;

        private static void Cycle(EnemyFleetLossWatch watch, float now, bool dying,
            float fleetAdvantage = WEAKER_FLEET)
        {
            watch.BeginCycle();
            if (dying)
            {
                watch.NoteMainForce(10f, fleetAdvantage, Vector3.one);
            }

            watch.FinishCycle(now);
        }

        // Run H (user 2026-12-09): the main force losing its local fight is an emergency only while the whole fleet is
        // weaker (fleet advantage below EVEN_FIGHT). Battle 20261209_223547: the Empire sat in emergency for 54 % of the
        // battle with a fleet advantage of 1.8–2.8.
        [TestCase(STRONGER_FLEET, false)]
        [TestCase(WEAKER_FLEET, true)]
        public void FleetEmergency_NeedsAFleetWeakerOverall(float fleetAdvantage, bool expected)
        {
            const float HOLD = EnemyFleetLossWatch.EMERGENCY_HOLD_SECONDS;
            EnemyFleetLossWatch watch = CreateFleetLossWatch();

            for (float now = 0f; now <= HOLD + 5f; now += 5f)
            {
                Cycle(watch, now, dying: true, fleetAdvantage);
            }

            Assert.That(watch.TryGet(false, out _, out _), Is.EqualTo(expected));
        }

        [Test]
        public void FleetEmergency_TurnsOffAHoldAfterTheFleetAdvantageReachesEven()
        {
            const float HOLD = EnemyFleetLossWatch.EMERGENCY_HOLD_SECONDS;
            EnemyFleetLossWatch watch = CreateFleetLossWatch();
            for (float now = 0f; now <= HOLD; now += 5f)
            {
                Cycle(watch, now, dying: true, WEAKER_FLEET);
            }

            Assert.That(watch.TryGet(false, out _, out _), Is.True, "Weaker fleet dying for the hold: on.");

            float risen = HOLD + 5f;
            for (float now = risen; now < risen + HOLD; now += 5f)
            {
                Cycle(watch, now, dying: true, EnemyStrategicDecisionModel.EVEN_FIGHT);
                Assert.That(watch.TryGet(false, out _, out _), Is.True, $"Still held at {now - risen:F0} s.");
            }

            Cycle(watch, risen + HOLD, dying: true, EnemyStrategicDecisionModel.EVEN_FIGHT);
            Assert.That(watch.TryGet(false, out _, out _), Is.False, "Even fleet for the hold: off.");
        }

        // W47 HoldBackAndCounter: the zone force waits at the hold-back point while the zone is quiet and goes in when
        // hostiles come to retake it.
        [Test]
        public void HoldBack_WaitsOutsideAndAttacksTheRetake()
        {
            var ship = new FakeShip(Vector3.zero, 1);
            Vector3 center = Vector3.zero;
            Vector3 holdBack = Vector3.right * (FleetCohesion.RADIUS * 3f);
            var zone = new EnemyZoneObjective();
            zone.Reset("zone:0", false, true, 0f, 0f, 0, null);
            zone.SetWorth(true, 0f, 0f);
            zone.SetHold(0f, false, 0f, 1f);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var guard = new EnemyStrategicDecision("test", EnemyStrategicState.GuardSite, 1);

            Vector3 quiet = EnemyZoneTaskRules.GetGuardPoint(EnemyZonePlan.HoldBackAndCounter, zone, center, holdBack);
            executor.Execute(guard, Context(new IShipEntity[] { ship }, guardPosition: quiet));
            Assert.That(orders.Calls.Single().Point, Is.EqualTo(holdBack), "Quiet zone: the force waits outside.");
            ship.WorldPosition = holdBack;
            orders.Calls.Clear();

            zone.SetHold(0f, true, 0f, 1f);
            Vector3 retake = EnemyZoneTaskRules.GetGuardPoint(EnemyZonePlan.HoldBackAndCounter, zone, center, holdBack);
            executor.Execute(guard, Context(new IShipEntity[] { ship }, guardPosition: retake));
            Assert.That(orders.Calls.Single().Action, Is.EqualTo(UnitOrderAction.AttackMove));
            Assert.That(orders.Calls.Single().Point, Is.EqualTo(center), "Hostiles near: the force hits the retake.");
        }

        [Test]
        public void StationPressure_DepletedShieldsStillUseFullMaximumDurability()
        {
            GameObject view = new GameObject("Damaged restored station");
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var station = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 400f, Shields = 0f },
                    owner.Id, 10) { MaximumDurability = 1000f };
                var locator = new EntityLocator();
                var tracker = new EnemyStationPressureTracker();
                var builder = CreateContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster,
                    null,
                    new TeamIntelRegistry(), new VisionService(roster, false, () => 0f), owner,
                    null, new TestHazards(), null, null, tracker, CreateRecovery(roster));

                builder.BaseThreat.Build(station);

                Assert.That(tracker.DurabilityFraction, Is.EqualTo(0.4f));
            }
            finally { UnityEngine.Object.DestroyImmediate(view); }
        }

[Test]
        public void StationDefense_TargetsAShipBeforeAWingAndKeepsIt()
        {
            GameObject stationView = new GameObject("Defended station");
            GameObject wingView = new GameObject("Attacking wing");
            GameObject shipView = new GameObject("Nearby ship");
            GameObject attackerView = new GameObject("Attacking ship");
            try
            {
                wingView.transform.position = Vector3.right * 820f;
                shipView.transform.position = Vector3.right * 840f;
                attackerView.transform.position = Vector3.left * 850f;
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var station = new FakeEntity(new FakeHealthModel(stationView.transform), owner.Id, 10)
                    { NavigationRadius = 800f };
                FakeEntity Hostile(GameObject view, long id, UnitTypeId type, bool attacks) =>
                    new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Human, id)
                    {
                        NavigationRadius = 50f, WeaponRange = 600f, UnitTypeId = type, Target = attacks ? station : null
                    };
                FakeEntity wing = Hostile(wingView, 11, UnitTypeId.Squadron(TestUnits.ARC170), true);
                FakeEntity ship = Hostile(shipView, 12, UnitTypeId.Ship(TestUnits.VENATOR), false);
                FakeEntity attacker = Hostile(attackerView, 13, UnitTypeId.Ship(TestUnits.VENATOR), true);
                var locator = new EntityLocator();
                var registry = new TeamIntelRegistry();
                void Report(FakeEntity hostile) => registry.Get(owner.Team).Report(new HostileSighting(hostile.Id,
                    hostile.UnitTypeId, hostile.Owner, new FormationPoint(
                        hostile.Status is IEntityTransformFacade body ? body.Transform.position.x : 0f, 0f),
                    1f, 1f, 1f, BattleClock.CurrentElapsed));
                foreach (FakeEntity hostile in new[] { wing, ship })
                {
                    locator.AddEntity(hostile);
                    Report(hostile);
                }
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null,
                    registry, new VisionService(roster, false, () => 0f), owner,
                    null, new TestHazards(), null, null, new EnemyStationPressureTracker(), CreateRecovery(roster));

                Assert.That(builder.BaseThreat.Build(station), Is.SameAs(ship),
                    "A threatening ship comes before a wing, even one attacking the station.");

                locator.AddEntity(attacker);
                Report(attacker);
                Assert.That(builder.BaseThreat.Build(station), Is.SameAs(ship),
                    "The defenders keep the ship they fight while it remains a threat.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stationView);
                UnityEngine.Object.DestroyImmediate(wingView);
                UnityEngine.Object.DestroyImmediate(shipView);
                UnityEngine.Object.DestroyImmediate(attackerView);
            }
        }

[TestCase("attacking", true)]
        [TestCase("weapon-tracked", true)]
        [TestCase("unrelated", false)]
        [TestCase("hidden", false)]
        [TestCase("hidden-after-damage", true)]
        [TestCase("cloaked", false)]
        [TestCase("destroyed", false)]
        [TestCase("lost", false)]
        [TestCase("out-of-range", false)]
        public void StationPressure_ExtendedFootprintRequiresVisibleLiveAttacker(string condition, bool expected)
        {
            GameObject stationView = new GameObject("Threatened station");
            GameObject attackerView = new GameObject("Bombardment attacker");
            try
            {
                attackerView.transform.position = Vector3.right * (condition == "out-of-range" ? 1600f : 1300f);
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var stationHealth = new FakeHealthModel(stationView.transform);
                FakeEntity station = new FakeEntity(stationHealth, owner.Id, 10)
                    { NavigationRadius = 800f };
                FakeHealthModel attackerHealth = new FakeHealthModel(attackerView.transform)
                    { IsDestroyed = condition == "destroyed" };
                FakeEntity attacker = new FakeEntity(attackerHealth, TestPlayers.Human, 11)
                {
                    NavigationRadius = 100f,
                    WeaponRange = 600f,
                    Target = condition == "unrelated" || condition == "weapon-tracked" ? null : station,
                    TrackedWeaponTarget = condition == "weapon-tracked" ? station : null
                };
                attacker.Modifiers.SetCloaked(condition == "cloaked");
                EntityLocator locator = new EntityLocator();
                if (condition != "lost")
                {
                    locator.AddEntity(attacker);
                }

                TeamIntelRegistry registry = new TeamIntelRegistry();
                bool damagedRecently = condition == "hidden-after-damage";
                if (!damagedRecently)
                {
                    registry.Get(owner.Team).Report(new HostileSighting(attacker.Id,
                        UnitTypeId.Ship(TestUnits.VENATOR), attacker.Owner,
                        new FormationPoint(attackerView.transform.position.x, 0f), 1f, 1f, 1f, BattleClock.CurrentElapsed));
                }

                UnitCombatProfileCatalog catalog = new UnitCombatProfileCatalog(null, null, null, null);
                Dictionary<UnitTypeId, UnitCombatProfile> profiles =
                    (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                        .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
                profiles.Add(attacker.UnitTypeId, new UnitCombatProfile(ShipClass.Capital, 1f, 1f,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));
                var pressure = new EnemyStationPressureTracker();
                if (damagedRecently)
                {
                    pressure.Update(station.Id, 2f, 2f, BattleClock.CurrentElapsed - 1f);
                    stationHealth.Shields = 0f;
                    pressure.Update(station.Id, 1f, 2f, BattleClock.CurrentElapsed);
                }
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, catalog,
                    registry, new VisionService(roster, condition == "hidden" || damagedRecently, () => 0f), owner,
                    null, new TestHazards(), null, null, pressure, CreateRecovery(roster));

                object target = builder.BaseThreat.Build(station);

                if (expected)
                {
                    Assert.That(target, Is.SameAs(attacker));
                    attacker.Modifiers.SetCloaked(true);
                    EnemyStrategicContextBuilder newGroup = builder.CreateGroupBuilder();
                    object hiddenTarget = newGroup.BaseThreat.Build(station);
                    Assert.That(hiddenTarget, Is.Null, "Hidden attackers supply no live target.");
                    Assert.That(pressure.HasPressure, Is.True, "A new group keeps player-wide pressure after contact loss.");
                    Assert.That(typeof(EnemyStrategicContextBuilder)
                        .GetField("_stationPressure", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(newGroup),
                        Is.SameAs(pressure));
                }
                else
                {
                    Assert.That(target, Is.Null);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(attackerView);
                UnityEngine.Object.DestroyImmediate(stationView);
            }
        }

        // J2 (battle 20261211_095512: the player-build log could not say what besieged the station): the
        // stationPressure row carries the station's attackers by kind, their distance span and the defense target.
        [Test]
        public void StationPressureRow_CountsTheStationAttackersByKind()
        {
            var views = new List<GameObject>();
            var locator = new EntityLocator();
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var registry = new TeamIntelRegistry();
                FakeEntity station = Add(10, Vector3.zero, owner.Id, 0f);
                station.NavigationRadius = 800f;
                FakeEntity ship = Add(11, Vector3.right * 1300f, TestPlayers.Human, 600f);
                FakeEntity squadron = Add(12, Vector3.left * 900f, TestPlayers.Human, 300f);
                squadron.UnitTypeId = UnitTypeId.Squadron(default);
                // Farther than the ship: the ship stays the defense target.
                FakeEntity platform = Add(13, Vector3.forward * 1400f, TestPlayers.Human, 700f);
                platform.IsDefendPlatform = true;
                foreach (FakeEntity attacker in new[] { ship, squadron, platform })
                {
                    attacker.Target = station;
                    Vector3 position = attacker.GetFacade<IEntityTransformFacade>().Transform.position;
                    registry.Get(owner.Team).Report(new HostileSighting(attacker.Id, attacker.UnitTypeId,
                        attacker.Owner, new FormationPoint(position.x, position.z), 1f, 1f, 1f,
                        BattleClock.CurrentElapsed));
                }

                var pressure = new EnemyStationPressureTracker();
                EnemyStrategicContextBuilder builder = CreateContextBuilder(
                    null, null, Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null,
                    registry, new VisionService(roster, false, () => 0f), owner,
                    null, new TestHazards(), null, null, pressure, CreateRecovery(roster));

                Assert.That(builder.BaseThreat.Build(station), Is.SameAs(ship), "A ship attacking the station is the target.");

                Assert.That(builder.BaseThreat.StationAttackerShips, Is.EqualTo(1));
                Assert.That(builder.BaseThreat.StationAttackerSquadrons, Is.EqualTo(1));
                Assert.That(builder.BaseThreat.StationAttackerStructures, Is.EqualTo(1));
                Assert.That(builder.BaseThreat.AttackerFields, Is.EqualTo(
                    $"ships=1;squadrons=1;structures=1;nearest=900;farthest=1400;defenseTarget={ship.UnitTypeId}"));
                Assert.That(pressure.HasPressure, Is.True);
                Assert.That(pressure.PressureRowFields, Does.StartWith("cause=visibleThreat;"));
                Assert.That(pressure.PressureRowFields, Does.Contain("defenseHolds=False"));

                builder.BaseThreat.Build(null);
                Assert.That(builder.BaseThreat.AttackerFields, Does.StartWith("ships=0;squadrons=0;structures=0;"),
                    "Without a station no attacker is counted.");
            }
            finally
            {
                foreach (GameObject view in views)
                {
                    UnityEngine.Object.DestroyImmediate(view);
                }
            }

            FakeEntity Add(long id, Vector3 position, PlayerId player, float weaponRange)
            {
                var view = new GameObject("Station pressure " + id);
                views.Add(view);
                view.transform.position = position;
                var entity = new FakeEntity(new FakeHealthModel(view.transform), player, id) { WeaponRange = weaponRange };
                locator.AddEntity(entity);
                return entity;
            }
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void OwnedSiteDefense_StrategicUsesKnownHostilesAndSquadronUsesLivePresence(bool known, bool present)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var sites = new SiteSource(new CaptureSiteStub(Vector3.zero) { Owner = TestPlayers.Enemy })
            {
                HostilePresent = present
            };
            IEnemyCaptureObjectiveSource source = SiteObjectives(sites, roster)[0];
            var intel = new HostileIntelModel();
            if (known)
            {
                intel.Report(new HostileSighting(1, UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human,
                    default, 100f, 0f, 1f, BattleClock.CurrentElapsed));
            }

            var strategic = new List<EnemyCaptureObjective>();
            var squadrons = new EnemySquadronCaptureAssignments();

            source.AddStrategicObjectives(strategic, intel);
            source.AddSquadronTargets(squadrons, new HostileIntelModel());

            Assert.That(strategic.Count, Is.EqualTo(known ? 1 : 0));
            if (known)
            {
                Assert.That(strategic[0].IsThreatened, Is.True);
            }

            Assert.That(squadrons.HasTargets, Is.EqualTo(present));
        }

        [TestCase(CaptureSiteState.Constructing)]
        [TestCase(CaptureSiteState.Operational)]
        public void BuiltHostileMine_RemainsAnObjectiveAfterVisionIsLost(CaptureSiteState state)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var site = new CaptureSiteStub(Vector3.zero) { Owner = TestPlayers.Human, FacilityState = state };
            IEnemyCaptureObjectiveSource source = SiteObjectives(new SiteSource(site), roster)[0];
            var objectives = new List<EnemyCaptureObjective>();
            var intel = new HostileIntelModel();

            source.AddStrategicObjectives(objectives, intel);
            Assert.That(objectives, Is.Empty);
            intel.ReportMine(new HostileSighting(2, default, TestPlayers.Human, default, 100f, 0f, 1f, 0f));
            intel.ForgetExpired(1000f);
            source.AddStrategicObjectives(objectives, intel);
            Assert.That(objectives.Single().BlockingFacilityId, Is.EqualTo(2));

            objectives.Clear();
            intel.Forget(2);
            site.Owner = PlayerId.None;
            site.FacilityState = null;
            source.AddStrategicObjectives(objectives, intel);
            Assert.That(objectives.Single().Id, Is.EqualTo("site:0"));
            Assert.That(objectives.Single().BlockingFacilityId, Is.Null);
        }

        [Test]
        public void CaptureSelection_SelectsCloserMine()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f);
            SiteSource sites = new SiteSource(new CaptureSiteStub(Vector3.right * 10f));
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, sites, new TestHazards());
            EnemyCaptureObjective objective = SelectCapture(builder);

            Assert.That(objective.Kind, Is.EqualTo(EnemyCaptureObjectiveType.Facility));
            Assert.That(objective.Position, Is.EqualTo(Vector3.right * 10f));
        }

        [TestCase(1f)]
        [TestCase(11f)]
        public void CaptureSelection_AttackedOwnedSitePreemptsCloserCaptureImmediately(float now)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f, Vector3.right * 1000f);
            zones.Zones[1].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            var defense = new MutableCaptureObjectiveSource();
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(),
                new TestHazards(), sources: new IEnemyCaptureObjectiveSource[] { defense });
            EnemyCaptureObjective initial = SelectCapture(builder, 0f);
            Assert.That(initial.Id, Is.EqualTo("zone:0"));
            defense.Objective = new EnemyCaptureObjective("owned-mine", EnemyCaptureObjectiveType.Facility,
                TestPlayers.Enemy, Vector3.right * 1000f, 10f, 0f, true);

            EnemyCaptureObjective selected = SelectCapture(builder, now);

            Assert.That(selected.Id, Is.EqualTo("owned-mine"),
                "Safe defense preempts both the minimum hold and a worse travel score.");
            Assert.That(selected.IsThreatened, Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CaptureSelection_DefensePreemptionStillRespectsReservationAndStall(bool reserved)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f, Vector3.right * 1000f);
            zones.Zones[1].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            var defense = new MutableCaptureObjectiveSource();
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(),
                new TestHazards(), sources: new IEnemyCaptureObjectiveSource[] { defense });
            EnemyCaptureObjective initial = SelectCapture(builder, 0f);
            defense.Objective = new EnemyCaptureObjective("owned-mine", EnemyCaptureObjectiveType.Facility,
                TestPlayers.Enemy, Vector3.right * 1000f, 10f, 0f, true);
            if (reserved)
            {
                builder.Capture.ReservedCaptureObjectives = new HashSet<string> { "owned-mine" };
            }
            else
            {
                builder.Capture.RejectedCaptureId = "owned-mine";
                builder.Capture.CaptureRetryAt = 20f;
            }

            Assert.That(SelectCapture(builder, 1f).Id, Is.EqualTo(initial.Id));
        }

        [Test]
        public void CaptureSelection_SkipsObjectiveReservedByAlliedAi()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f, Vector3.right * 1000f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            builder.TeamCooperation.PublishReservations(TestPlayers.SecondEnemy, new[] { "zone:0" });

            Assert.That(SelectCapture(builder).Id, Is.EqualTo("zone:1"));
        }

        [Test]
        public void CaptureSelection_KeepsHeldObjectiveAgainstHigherIndexAllyClaim()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f, Vector3.right * 1000f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            builder.TeamCooperation.PublishReservations(TestPlayers.Enemy, new[] { "zone:0" });
            builder.TeamCooperation.AddReservations(TestPlayers.SecondEnemy, new[] { "zone:0" });

            Assert.That(SelectCapture(builder).Id, Is.EqualTo("zone:0"));
        }

        [Test]
        public void CaptureSelection_PrefersCloserZoneOverFartherMine()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 10f);
            SiteSource sites = new SiteSource(new CaptureSiteStub(Vector3.right * 100f));
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, sites, new TestHazards());
            EnemyCaptureObjective objective = SelectCapture(builder);

            Assert.That(objective.Kind, Is.EqualTo(EnemyCaptureObjectiveType.ReinforcementZone));
            Assert.That(objective.Position, Is.EqualTo(Vector3.right * 10f));
        }

        [Test]
        public void MainForceCaptureSelection_PicksNearbyMineOverDistantCentralRelay()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            Vector3 relay = Vector3.right * 800f;
            var zones = new ZoneSource(roster, relay);
            var sites = new SiteSource(new CaptureSiteStub(Vector3.right * 100f));
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, sites, new TestHazards());
            builder.Group.PreferStrategicObjectives = true;
            builder.Group.StrategicCenter = relay;

            Assert.That(SelectCapture(builder).Id, Is.EqualTo("site:0"));
        }

        [Test]
        public void CaptureSelection_WithoutZonesStillSelectsMine()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            SiteSource sites = new SiteSource(new CaptureSiteStub(Vector3.right * 10f));
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster), sites,
                new TestHazards());
            EnemyCaptureObjective objective = SelectCapture(builder);

            Assert.That(objective.Kind, Is.EqualTo(EnemyCaptureObjectiveType.Facility));
            Assert.That(objective.Position, Is.EqualTo(Vector3.right * 10f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CaptureSelection_ZoneVerdictWeighsTheGroupForceAgainstEveryZoneDefender(bool hasZoneFighter)
        {
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            Vector3 destination = Vector3.right * 3000f;
            var zones = new ZoneSource(roster, destination);
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", flags).GetValue(catalog);
            var capitalDamage = new float[ForceComposition.ClassSlots];
            capitalDamage[(int)ShipClass.Capital] = 1f;
            var noDamage = new float[ForceComposition.ClassSlots];
            var noHangar = Array.Empty<UnitCombatProfile>();
            UnitTypeId capital = UnitTypeId.Ship(TestUnits.VENATOR);
            UnitTypeId frigate = UnitTypeId.Ship(TestUnits.ARQUITENS);
            UnitTypeId fighter = UnitTypeId.Squadron(TestUnits.VULTURE);
            profiles.Add(capital, new UnitCombatProfile(ShipClass.Capital, 1f, 0f, capitalDamage, noDamage, noDamage, noHangar));
            profiles.Add(frigate, new UnitCombatProfile(ShipClass.Frigate, 1000f, 0f, noDamage, noDamage, noDamage, noHangar));
            profiles.Add(fighter, new UnitCombatProfile(ShipClass.Fighter, 1f, 0f, noDamage, noDamage, noDamage, noHangar));
            var registry = new TeamIntelRegistry();
            HostileIntelModel intel = registry.Get(owner.Team);
            intel.Report(new HostileSighting(1, capital, TestPlayers.Human, new FormationPoint(3000f, 0f), 1f, 0f, 1f, 0f));
            intel.Report(new HostileSighting(2, frigate, TestPlayers.Human, new FormationPoint(3000f, 0f), 1000f, 0f, 1f, 0f));
            if (hasZoneFighter)
            {
                intel.Report(new HostileSighting(3, fighter, TestPlayers.Human, new FormationPoint(3000f, 0f), 1f, 0f, 1f, 0f));
            }

            var builder = CreateContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(),
                new EntityLocator(), null, roster, catalog, registry, new VisionService(roster, false, () => 0f),
                owner, null, new TestHazards(), zones, null, new EnemyStationPressureTracker(), CreateRecovery(roster, zones));
            var ships = builder.Group.OwnShips;
            ships.Add(new FakeShip(destination, 4));
            var ownForce = builder.Group.OwnForce;
            ownForce.Add(CombatForce(60000f, 0.01f, fighterDps: 10f));

            // The zone fighter increases the killable hull share, lifting the advantage from below to above an even fight.
            EnemyCaptureObjective selected = SelectCapture(builder);
            if (hasZoneFighter)
            {
                Assert.That(selected?.Id, Is.EqualTo("zone:0"));
            }
            else
            {
                Assert.That(selected, Is.Null);
                Assert.That(builder.Capture.AssembleArea,
                    Is.EqualTo(0), "A zone the group cannot take yet is an assembly target, not a bare rejection.");
            }
        }

        [Test]
        public void CaptureSelection_WithoutZonesSelectsSatelliteAfterOwningAllLocalMines()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            SiteSource sites = new SiteSource(
                new CaptureSiteStub(Vector3.right * 20f) { Owner = TestPlayers.Enemy },
                new CaptureSiteStub(Vector3.right * 30f) { Owner = TestPlayers.Enemy },
                new CaptureSiteStub(Vector3.right * 10f) { Kind = CaptureSiteKind.Satellite });
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster), sites,
                new TestHazards());

            EnemyCaptureObjective objective = SelectCapture(builder);

            Assert.That(objective.Id, Is.EqualTo("site:2"));
            Assert.That(objective.Position, Is.EqualTo(Vector3.right * 10f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CaptureSelection_SatellitePadIsCapturableBeforeItsPointMinesAreOwned(bool hasUnownedLocalMine)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            CaptureSiteStub mine = new CaptureSiteStub(Vector3.right * 100f)
            {
                Owner = hasUnownedLocalMine ? PlayerId.None : TestPlayers.Enemy,
                // Same point as the pad: a pad alone at its point is a free lane pad, never a ship objective (W22).
                PointId = 0
            };
            SiteSource sites = new SiteSource(mine,
                new CaptureSiteStub(Vector3.right * 10f) { Kind = CaptureSiteKind.Satellite });
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster), sites,
                new TestHazards());

            EnemyCaptureObjective objective = SelectCapture(builder);

            // Pads come first at every point: satellites hold the point, mines follow. Owning the mines is not required.
            Assert.That(objective.Id, Is.EqualTo("site:1"));
        }

        // User 2026-12-07: captures have no hazard term; the nearest objective wins inside an ion storm too.
        [TestCase(false)]
        [TestCase(true)]
        public void CaptureSelection_IgnoresIonStorms_NearestObjectiveWins(bool nearestIsMine)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = nearestIsMine
                ? new ZoneSource(roster, Vector3.right * 200f)
                : new ZoneSource(roster, Vector3.right * 100f, Vector3.right * 200f);
            SiteSource sites = nearestIsMine
                ? new SiteSource(new CaptureSiteStub(Vector3.right * 100f))
                : new SiteSource();
            SpaceHazardData data = ScriptableObject.CreateInstance<SpaceHazardData>();
            try
            {
                SerializedObject serialized = new SerializedObject(data);
                serialized.FindProperty("<DisablesShields>k__BackingField").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                TestHazards hazards = new TestHazards
                {
                    Sources = new IHazardSource[]
                    {
                        TestHazards.CreateEllipse(data, Vector3.right * 100f, Vector3.right, 20f, 20f)
                    }
                };
                EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, sites, hazards);

                EnemyCaptureObjective objective = SelectCapture(builder);

                Assert.That(objective.Kind, Is.EqualTo(nearestIsMine
                    ? EnemyCaptureObjectiveType.Facility : EnemyCaptureObjectiveType.ReinforcementZone));
                Assert.That(objective.Position, Is.EqualTo(Vector3.right * 100f));
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        [Test]
        public void CaptureSelection_OwnershipChangeInvalidatesCommittedZone()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f, Vector3.right * 200f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            EnemyCaptureObjective first = SelectCapture(builder);
            Assert.That(first.Position, Is.EqualTo(Vector3.right * 100f));
            zones.Zones[0].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);

            EnemyCaptureObjective replacement = SelectCapture(builder);

            Assert.That(replacement.Id, Is.Not.EqualTo(first.Id));
            Assert.That(replacement.Position, Is.EqualTo(Vector3.right * 200f));
        }

        [Test]
        public void RetreatAnchor_RemainsSafeAfterRetreatReservesItsDestination()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            Vector3 anchor = Vector3.right * 100f;
            ZoneSource zones = new ZoneSource(roster, anchor);
            zones.Zones[0].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            TestHazards hazards = new TestHazards();
            RetreatObstacleProvider obstacles = new RetreatObstacleProvider();
            ShipNavigationService navigation = new ShipNavigationService(obstacles, hazards, new OfflineSession(PlayerId.None),
                new BattleClock(null));
            UnitOrderSettings settings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            SpaceHazardData hazardData = ScriptableObject.CreateInstance<SpaceHazardData>();
            GameObject view = new GameObject("Retreat reservation test");
            try
            {
                EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), hazards, navigation);
                List<IShipEntity> ships = builder.Group.OwnShips;
                ((FakeShip)ships[0]).WorldPosition = Vector3.zero;
                EnemyRouteSafety routeSafety = builder.RouteSafety;
                Assert.That(routeSafety.FindRetreatAnchor(Vector3.zero, null), Is.EqualTo(anchor));

                Vector2Range range = new Vector2Range();
                Type rangeType = range.GetType().BaseType;
                rangeType.GetField("<Min>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(range, Vector2.one * -250f);
                rangeType.GetField("<Max>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(range, Vector2.one * 250f);
                NavigationRetreatFacade retreat = new NavigationRetreatFacade(navigation, range);
                FakeEntity receiver = new FakeEntity(new FakeHealthModel(view.transform), TestPlayers.Enemy, 1)
                    { RetreatCommand = retreat };
                UnitOrderService orders = new UnitOrderService(new EntityLocator(), null, settings, obstacles,
                    new PaceClusterMergeService(settings, obstacles), UnlimitedFocusFireSlots.Instance,
                    new UnitOrderGroups());

                orders.IssueRetreat(new IEntity[] { receiver }, anchor);

                Assert.That(retreat.Destination, Is.EqualTo(anchor));
                Assert.That(navigation.IsPositionClear(anchor, retreat.NavigationRadius), Is.False,
                    "The real retreat route must reserve its destination before the next strategic evaluation.");
                Assert.That(routeSafety.FindRetreatAnchor(Vector3.zero, null), Is.EqualTo(anchor));

                obstacles.Contacts.Add(new ObstacleContact(anchor, 30f, false));
                Assert.That(routeSafety.FindRetreatAnchor(Vector3.zero, null), Is.Null,
                    "Ignoring destination reservations must still reject static obstacles.");
                obstacles.Contacts.Clear();
                SerializedObject serialized = new SerializedObject(hazardData);
                serialized.FindProperty("<DisablesShields>k__BackingField").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                hazards.Sources = new IHazardSource[]
                    { TestHazards.CreateEllipse(hazardData, anchor, Vector3.right, 20f, 20f) };
                Assert.That(routeSafety.FindRetreatAnchor(Vector3.zero, null), Is.Null,
                    "Ignoring destination reservations must still reject increased ion risk.");
            }
            finally
            {
                navigation.Dispose();
                UnityEngine.Object.DestroyImmediate(settings);
                UnityEngine.Object.DestroyImmediate(hazardData);
                UnityEngine.Object.DestroyImmediate(view);
            }
        }

        // Telemetry: the withdraw point search names why it found no point (withdraw= in decision and sample rows).
        [Test]
        public void WithdrawBlock_NamesWhyTheLastSearchFoundNoPoint()
        {
            var views = new List<GameObject>();
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var locator = new EntityLocator();
                var intel = new TeamIntelRegistry();
                EnemyStrategicContextBuilder builder = CreateContextBuilder(null, null,
                    Array.Empty<IEnemyCaptureObjectiveSource>(), locator, null, roster, null, intel,
                    new VisionService(roster, false, () => 0f), owner, null, new TestHazards(), null, null,
                    new EnemyStationPressureTracker(), CreateRecovery(roster));
                EnemyRouteSafety routeSafety = builder.RouteSafety;
                Vector3 home = Vector3.right * 3000f;

                Assert.That(routeSafety.FindWithdrawPoint(Vector3.zero, home), Is.Null);
                Assert.That(routeSafety.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.NoOwnShips));

                builder.Group.OwnShips.Add(new FakeShip(Vector3.zero, 1));
                builder.Group.OwnForce.AddNew(Profile(1f, 0.01f), false);
                Assert.That(routeSafety.FindWithdrawPoint(Vector3.zero, home), Is.Null);
                Assert.That(routeSafety.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.NoLocalThreat));

                builder.Group.LocalThreatForce.AddNew(Profile(100f, 10f), false);
                Assert.That(routeSafety.FindWithdrawPoint(Vector3.zero, home), Is.EqualTo(home));
                Assert.That(routeSafety.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.None));

                Assert.That(routeSafety.FindWithdrawPoint(Vector3.zero, Vector3.right), Is.Null);
                Assert.That(routeSafety.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.AtPoint));

                // A strong hostile ahead on the way home, out of its weapon reach of the group.
                FakeEntity blocker = AddEntity("Blocker", 10, Vector3.right * 1500f);
                blocker.WeaponRange = 100f;
                Report(blocker);
                RefreshTeamPicture(builder, BattleClock.CurrentElapsed);
                Assert.That(routeSafety.FindWithdrawPoint(Vector3.zero, home), Is.Null);
                Assert.That(routeSafety.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.CutOff));

                // A hostile whose guns reach the group: it stays, unless the fight is lost.
                FakeEntity gun = AddEntity("Gun", 11, Vector3.right * 100f);
                gun.WeaponRange = 500f;
                Report(gun);
                Assert.That(routeSafety.FindWithdrawPoint(Vector3.zero, home), Is.Null);
                Assert.That(routeSafety.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.UnderFire));
                Assert.That(routeSafety.FindWithdrawPoint(Vector3.zero, home, losingFight: true), Is.Null);
                Assert.That(routeSafety.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.CutOff),
                    "A lost fight skips the under-fire check; the later checks keep their order.");

                FakeEntity AddEntity(string name, long id, Vector3 position)
                {
                    var view = new GameObject(name);
                    views.Add(view);
                    view.transform.position = position;
                    var entity = new FakeEntity(new FakeHealthModel(view.transform) { Hull = 10000f, Shields = 0f },
                        TestPlayers.Human, id);
                    locator.AddEntity(entity);
                    return entity;
                }

                void Report(FakeEntity entity)
                {
                    Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                    intel.Get(owner.Team).Report(new HostileSighting(entity.Id, entity.UnitTypeId, entity.Owner,
                        new FormationPoint(position.x, position.z), entity.Health().Hull, 0f, 1f, BattleClock.CurrentElapsed));
                }

                UnitCombatProfile Profile(float hull, float capitalDps)
                {
                    var damage = new float[ForceComposition.ClassSlots];
                    damage[(int)ShipClass.Capital] = capitalDps;
                    return new UnitCombatProfile(ShipClass.Capital, hull, 0f, damage, damage,
                        new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                }
            }
            finally
            {
                foreach (GameObject view in views)
                {
                    UnityEngine.Object.DestroyImmediate(view);
                }
            }
        }

        [Test]
        public void CaptureSelection_InactiveCandidateDoesNotStallBeforeCaptureStarts()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            EnemyCaptureObjective first = SelectCapture(builder, 0f);
            builder.Capture.ReportCaptureExecution(null, 0f);

            EnemyCaptureObjective afterDefense = SelectCapture(builder, 30f);
            Assert.That(afterDefense.Id, Is.EqualTo(first.Id));
            builder.Capture.ReportCaptureExecution(null, 30f);

            EnemyCaptureObjective afterRetreat = SelectCapture(builder, 60f);
            Assert.That(afterRetreat.Id, Is.EqualTo(first.Id));
            builder.Capture.ReportCaptureExecution(afterRetreat, 60f);

            Assert.That(SelectCapture(builder, 79f).Id, Is.EqualTo(first.Id));
            Assert.That(SelectCapture(builder, 80f), Is.Null);
        }

        [Test]
        public void CaptureSelection_InterruptedCapturePausesItsStallBudget()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            EnemyCaptureObjective first = SelectCapture(builder, 0f);
            builder.Capture.ReportCaptureExecution(first, 0f);
            Assert.That(SelectCapture(builder, 8f).Id, Is.EqualTo(first.Id));
            builder.Capture.ReportCaptureExecution(null, 8f);

            EnemyCaptureObjective afterDefense = SelectCapture(builder, 40f);
            Assert.That(afterDefense.Id, Is.EqualTo(first.Id));
            builder.Capture.ReportCaptureExecution(null, 40f);
            EnemyCaptureObjective afterRetreat = SelectCapture(builder, 70f);
            Assert.That(afterRetreat.Id, Is.EqualTo(first.Id));
            builder.Capture.ReportCaptureExecution(afterRetreat, 70f);

            Assert.That(SelectCapture(builder, 81f).Id, Is.EqualTo(first.Id));
            Assert.That(SelectCapture(builder, 82f), Is.Null);
        }

        [Test]
        public void CaptureSelection_ExecutedStallRejectsObjectiveForTwentySeconds()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 100f, Vector3.right * 200f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            EnemyCaptureObjective first = SelectCapture(builder, 0f);
            builder.Capture.ReportCaptureExecution(first, 0f);

            EnemyCaptureObjective alternative = SelectCapture(builder, 20f);
            Assert.That(alternative.Id, Is.Not.EqualTo(first.Id));
            builder.Capture.ReportCaptureExecution(null, 20f);
            zones.Zones[1].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);

            Assert.That(SelectCapture(builder, 39f), Is.Null);
            Assert.That(SelectCapture(builder, 40f).Id, Is.EqualTo(first.Id));
        }

        [Test]
        public void Allocation_EveryShipGetsATaskInTheCycleItArrives()
        {
            var (planner, _, orders, weak, strong, second) = AllocationPlanner(defended: true);
            IShipEntity[] ships = { weak, strong, second };
            planner.Reconcile(ships);

            planner.Allocate(ships, new HashSet<string>(), stationPressure: false);

            EnemyShipTaskGroup force = planner.Groups.Single(group => group.IsCaptureDetachment);
            Assert.That(force.ContextBuilder.AssignedZoneId, Is.EqualTo("zone:0"));
            Assert.That(planner.Groups.SelectMany(group => group.Ships), Is.EquivalentTo(ships),
                "Every ship has a task in the cycle it arrives.");
            // Ships not in the zone force stay with the main force; none forms a group of its own.
            Assert.That(planner.Groups.Where(group => !group.IsCaptureDetachment), Is.All.Matches<EnemyShipTaskGroup>(
                group => group.IsMainForce));
            Assert.That(orders.Calls, Is.Empty, "Allocation itself must not issue orders.");
        }

        [Test]
        public void Allocation_PoolFarTooWeakGathers_ReinforcedPoolSendsTheWinningShip()
        {
            var (planner, _, _, weak, strong, _) = AllocationPlanner(defended: true);
            planner.Reconcile(new IShipEntity[] { weak });
            planner.Allocate(new IShipEntity[] { weak }, new HashSet<string>(), stationPressure: false);

            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.False,
                "A pool far below the defenders gathers instead of feeding a lone ship into the zone.");

            IShipEntity[] reinforced = { weak, strong };
            planner.Reconcile(reinforced);
            planner.Allocate(reinforced, new HashSet<string>(), stationPressure: false);

            // The strong ship beats the zone alone; a won zone takes no leftover (battle 20261207_125225), so the weak
            // ship stays with the main force.
            Assert.That(planner.Groups.Single(group => group.IsCaptureDetachment).Ships, Is.EquivalentTo(new[] { strong }));
            Assert.That(planner.Groups.Single(group => group.IsMainForce).Ships, Does.Contain(weak));
        }

        [Test]
        public void Allocation_FreeZoneTakesOneShipAndPublishesTheZoneForAllies()
        {
            var (planner, _, _, weak, _, _) = AllocationPlanner(defended: false);
            IShipEntity[] ships = { weak };
            var reserved = new HashSet<string>();
            planner.Reconcile(ships);

            planner.Allocate(ships, reserved, stationPressure: false);

            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.True);
            Assert.That(planner.Groups.Single().Ships.Single(), Is.SameAs(weak));
            Assert.That(reserved, Does.Contain("expansion:0"));
        }

        [Test]
        public void Allocation_StationPressureBelowCriticalStillSendsForces()
        {
            var (planner, _, _, weak, strong, _) = AllocationPlanner(defended: false);
            IShipEntity[] ships = { weak, strong };
            planner.Reconcile(ships, stationPressure: true);

            planner.Allocate(ships, new HashSet<string>(), stationPressure: true);

            Assert.That(planner.Groups.Any(group => group.IsCaptureDetachment), Is.True);
        }

        [Test]
        public void Allocation_PausesWhileTheStationIsCritical()
        {
            var (planner, builder, _, weak, strong, _) = AllocationPlanner(defended: false);
            var pressure = (EnemyStationPressureTracker)typeof(EnemyStrategicContextBuilder)
                .GetField("_stationPressure", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(builder);
            // Critical by time-to-loss: a durability share alone no longer makes a station critical (W36).
            pressure.Update(1, 100f, 100f, 0f, visibleThreatId: 9);
            pressure.Update(1, 40f, 100f, 1f, visibleThreatId: 9);
            Assert.That(pressure.IsStationCritical, Is.True);
            // With money the station buys defenders: no ship leaves.
            builder.OwnReinforcement = new EnemyReinforcementBudget(EnemyShipTaskGroupPlanner.SIEGE_RAID_BANK,
                float.PositiveInfinity, 0f);
            IShipEntity[] ships = { weak, strong };
            planner.Reconcile(ships, stationPressure: true);

            planner.Allocate(ships, new HashSet<string>(), stationPressure: true);

            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.False);
            Assert.That(planner.Groups.Single().Ships, Is.EquivalentTo(ships));
        }

        // User 2026-12-07: under siege with no money, a few ships still take an empty zone.
        [Test]
        public void Allocation_BrokeAiUnderSiegeStillTakesAnEmptyZone()
        {
            var (planner, builder, _, weak, strong, _) = AllocationPlanner(defended: false);
            var pressure = (EnemyStationPressureTracker)typeof(EnemyStrategicContextBuilder)
                .GetField("_stationPressure", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(builder);
            pressure.Update(1, 100f, 100f, 0f, visibleThreatId: 9);
            pressure.Update(1, 40f, 100f, 1f, visibleThreatId: 9);
            builder.OwnReinforcement = new EnemyReinforcementBudget(0f, float.PositiveInfinity, 0f);
            IShipEntity[] ships = { weak, strong };
            planner.Reconcile(ships, stationPressure: true);

            planner.Allocate(ships, new HashSet<string>(), stationPressure: true);

            Assert.That(planner.Groups.Any(group => group.IsCaptureDetachment), Is.True);
        }

        // J1 (battle 20261211_095512: the whole fleet sat at home ~20 min at defense advantage 6.24 and the station
        // fell anyway): while the defense holds a home guard keeps the detachment the station needs, nearest ships
        // first, and the rest of the main force is released.
        [Test]
        public void HomeGuard_KeepsTheDetachmentWhileTheDefenseHolds()
        {
            var (planner, builder, _, weak, strong, second) = AllocationPlanner(defended: false);
            EnemyStationPressureTracker pressure = builder.StationPressure;
            HoldDefense(pressure, advantage: 6f);
            IShipEntity[] ships = { weak, strong, second };

            planner.Reconcile(ships, stationPressure: true);

            EnemyShipTaskGroup main = planner.Groups.Single(group => group.IsMainForce);
            EnemyShipTaskGroup guard = planner.Groups.Single(group => !group.IsMainForce && !group.IsCaptureDetachment);
            Assert.That(guard.Ships.Count, Is.EqualTo(EnemyDefendBaseState.DetachmentShips(ships.Length, 6f)));
            Assert.That(guard.Ships, Is.EquivalentTo(new[] { strong, second }), "The ships nearest the station stay.");
            Assert.That(main.Ships, Is.EquivalentTo(new[] { weak }), "The rest of the main force is released.");
            Assert.That(pressure.HomeGuardShips, Is.EqualTo(guard.Ships.Count));
            Assert.That(pressure.ReleasedShips, Is.EqualTo(main.Ships.Count));
        }

        // J1: membership is stable while the defense holds; the guard is never pooled for zones.
        [Test]
        public void HomeGuard_MembershipDoesNotFlipBetweenCycles()
        {
            var (planner, builder, _, weak, strong, second) = AllocationPlanner(defended: false);
            HoldDefense(builder.StationPressure, advantage: 6f);
            IShipEntity[] ships = { weak, strong, second };
            planner.Reconcile(ships, stationPressure: true);
            EnemyShipTaskGroup guard = planner.Groups.Single(group => !group.IsMainForce && !group.IsCaptureDetachment);
            IShipEntity[] kept = guard.Ships.ToArray();

            planner.Allocate(ships, new HashSet<string>(), stationPressure: true);
            planner.Reconcile(ships, stationPressure: true);
            planner.Allocate(ships, new HashSet<string>(), stationPressure: true);
            planner.Reconcile(ships, stationPressure: true);

            Assert.That(guard.Ships, Is.EquivalentTo(kept), "Unchanged inputs keep the same detachment.");
            Assert.That(planner.Groups.Where(group => group != guard).SelectMany(group => group.Ships),
                Is.EquivalentTo(new[] { weak }), "Guard ships are never sent to a zone; the released ship is.");
            Assert.That(planner.Groups.Single(group => group.IsCaptureDetachment).Ships, Is.EquivalentTo(new[] { weak }),
                "The released ship takes the free zone under the normal rules.");
        }

        // J1: a lower advantage, a critical station or the end of the hold brings everyone back to today's defense.
        [TestCase("weaker")]
        [TestCase("critical")]
        public void HomeGuard_RejoinsTheMainForceWhenTheDefenseStopsHolding(string cause)
        {
            var (planner, builder, _, weak, strong, second) = AllocationPlanner(defended: false);
            EnemyStationPressureTracker pressure = builder.StationPressure;
            float now = HoldDefense(pressure, advantage: 6f);
            IShipEntity[] ships = { weak, strong, second };
            planner.Reconcile(ships, stationPressure: true);
            Assert.That(planner.Groups.Count, Is.EqualTo(2));

            if (cause == "weaker")
            {
                pressure.DefenseAdvantage = EnemyStationPressureTracker.DEFENSE_BREAKS_ADVANTAGE - 0.1f;
            }
            else
            {
                pressure.Update(1, 500f, 1000f, now + 1f, visibleThreatId: 9);
                Assert.That(pressure.IsStationCritical, Is.True);
            }
            pressure.NoteDefense(now + 1f);
            planner.Reconcile(ships, stationPressure: true);

            EnemyShipTaskGroup main = planner.Groups.Single();
            Assert.That(main.IsMainForce, Is.True);
            Assert.That(main.Ships, Is.EquivalentTo(ships), "Everyone defends the station as before.");
            Assert.That(pressure.HomeGuardShips, Is.Zero);
            Assert.That(pressure.ReleasedShips, Is.Zero);
        }

        // J1: at the hold advantage the detachment is every home ship: no guard, the main force defends as before.
        [Test]
        public void HomeGuard_IsNotFormedWhenTheDetachmentNeedsEveryShip()
        {
            var (planner, builder, _, weak, strong, second) = AllocationPlanner(defended: false);
            HoldDefense(builder.StationPressure, advantage: EnemyStationPressureTracker.DEFENSE_HOLDS_ADVANTAGE);
            IShipEntity[] ships = { weak, strong, second };

            planner.Reconcile(ships, stationPressure: true);

            Assert.That(planner.Groups.Single().IsMainForce, Is.True);
            Assert.That(planner.Groups.Single().Ships, Is.EquivalentTo(ships));
        }

        /// <summary>Visible attacker, no losses, <paramref name="advantage"/> for the hold time; returns the battle time.</summary>
        private static float HoldDefense(EnemyStationPressureTracker pressure, float advantage)
        {
            pressure.Update(1, 1000f, 1000f, 0f, visibleThreatId: 9);
            pressure.DefenseAdvantage = advantage;
            pressure.NoteDefense(0f);
            float now = EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS;
            pressure.Update(1, 1000f, 1000f, now, visibleThreatId: 9);
            pressure.NoteDefense(now);
            Assert.That(pressure.DefenseHolds, Is.True);
            return now;
        }

        [Test]
        public void Allocation_ForceReturnsToTheReserveOnceItsZoneIsTaken()
        {
            var (planner, builder, _, weak, _, _) = AllocationPlanner(defended: false);
            IShipEntity[] ships = { weak };
            planner.Reconcile(ships);
            planner.Allocate(ships, new HashSet<string>(), stationPressure: false);
            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.True);

            var zones = (IReinforcementZoneSource)typeof(EnemyStrategicContextBuilder)
                .GetField("_zones", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(builder);
            zones.Zones[0].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            RefreshTeamPicture(builder, BattleClock.CurrentElapsed);
            planner.Reconcile(ships);
            planner.Allocate(ships, new HashSet<string>(), stationPressure: false);

            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.False);
            Assert.That(planner.Groups.Single().Ships.Single(), Is.SameAs(weak));
        }

        // W49: a zone group emptied for a cycle comes back with its memory when its zone gets ships again.
        [Test]
        public void Allocation_EmptiedZoneGroupKeepsItsMemory()
        {
            var (planner, _, _, weak, _, _) = AllocationPlanner(defended: true);
            IShipEntity[] ships = { weak };
            planner.Reconcile(ships);
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo getOrCreate = typeof(EnemyShipTaskGroupPlanner).GetMethod("GetOrCreateZoneGroup", flags);
            var force = (EnemyShipTaskGroup)getOrCreate.Invoke(planner, new object[] { "zone:0" });
            planner.Groups[0].Ships.Remove(weak);
            force.Ships.Add(weak);
            typeof(EnemyShipTaskGroupPlanner).GetMethod("RebuildGroups", flags).Invoke(planner, null);

            planner.Reconcile(Array.Empty<IShipEntity>());
            Assert.That(planner.Groups.Any(group => group.IsCaptureDetachment), Is.False,
                "An empty force is not evaluated.");

            Assert.That(getOrCreate.Invoke(planner, new object[] { "zone:0" }), Is.SameAs(force),
                "The zone's force comes back with its decision state and order memory.");
        }

        // P4 (user 2026-12-09): a hero ship is the main force's flagship; the zone allocator never sends it to a zone,
        // also where an ordinary ship alone would take the free zone (Allocation_FreeZoneTakesOneShipAndPublishesTheZoneForAllies).
        [Test]
        public void Allocation_FlagshipIsNeverSentToAZone()
        {
            var (planner, _, _, weak, _, _) = AllocationPlanner(defended: false,
                heroShips: new TestHeroShips(TestUnits.VENATOR));
            IShipEntity[] ships = { weak };
            planner.Reconcile(ships);

            planner.Allocate(ships, new HashSet<string>(), stationPressure: false);

            Assert.That(planner.Groups.Any(group => group.IsCaptureDetachment), Is.False);
            EnemyShipTaskGroup main = planner.Groups.Single(group => group.IsMainForce);
            Assert.That(main.Ships, Does.Contain(weak));
            Assert.That(planner.Flagship, Is.SameAs(weak));
        }

        // P4: a flagship that sits in a zone force (landed before the rule, or restored) rejoins the main force.
        [Test]
        public void Reconcile_FlagshipInAZoneForce_RejoinsTheMainForce()
        {
            var (planner, _, _, weak, _, _) = AllocationPlanner(defended: true,
                heroShips: new TestHeroShips(TestUnits.VENATOR));
            IShipEntity[] ships = { weak };
            planner.Reconcile(ships);
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var force = (EnemyShipTaskGroup)typeof(EnemyShipTaskGroupPlanner).GetMethod("GetOrCreateZoneGroup", flags)
                .Invoke(planner, new object[] { "zone:0" });
            planner.Groups[0].Ships.Remove(weak);
            force.Ships.Add(weak);
            typeof(EnemyShipTaskGroupPlanner).GetMethod("RebuildGroups", flags).Invoke(planner, null);

            planner.Reconcile(ships);

            Assert.That(force.Ships, Is.Empty);
            Assert.That(planner.Groups.Single().IsMainForce, Is.True);
            Assert.That(planner.Groups.Single().Ships, Is.EquivalentTo(ships));
            Assert.That(planner.Flagship, Is.SameAs(weak));
        }

        // P4 (user 2026-12-24): only a hero of cruiser size or larger leads the fleet; a hero corvette is an ordinary ship.
        [TestCase(ShipClass.Corvette, false)]
        [TestCase(ShipClass.Frigate, false)]
        [TestCase(ShipClass.Cruiser, true)]
        [TestCase(ShipClass.Dreadnought, true)]
        public void Flagship_IsAHeroOfCruiserSizeOrLarger(ShipClass shipClass, bool leads)
        {
            var locator = new EntityLocator();
            locator.AddEntity(new FakeEntity(new FakeHealthModel(null) { ShipClass = shipClass }, TestPlayers.Enemy, 1));
            IShipEntity[] ships = { new FakeShip(Vector3.zero, 1) };
            var flagship = new EnemyFlagship(locator, new TestHeroShips(TestUnits.VENATOR));

            Assert.That(flagship.IsFlagship(ships[0]), Is.EqualTo(leads));
            Assert.That(flagship.Find(ships), Is.SameAs(leads ? ships[0] : null));
        }

        // W48: a last stand recalls every force into the reserve, which may only defend, guard or fight locally, and
        // holds for its latch time.
        [Test]
        public void LastStand_MergesEveryForceIntoTheReserveForItsLatchTime()
        {
            var (planner, _, _, weak, _, _) = AllocationPlanner(defended: false);
            IShipEntity[] ships = { weak };
            planner.Reconcile(ships);
            planner.Allocate(ships, new HashSet<string>(), stationPressure: false, now: 1f);
            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.True, "Without a last stand a force goes out.");

            EnemyLastStandLatch latch = planner.Fallback.LastStandLatch;
            latch.Update(EnemyLastStandLatch.ADVANTAGE * 0.5f, stationThreatened: true, now: 2f);
            planner.Reconcile(ships);
            planner.Allocate(ships, new HashSet<string>(), stationPressure: false, now: 3f);

            Assert.That(planner.IsLastStand, Is.True);
            EnemyShipTaskGroup reserve = planner.Groups.Single();
            Assert.That(reserve.IsMainForce, Is.True);
            Assert.That(reserve.Ships, Is.EquivalentTo(ships), "Every force comes home.");
            Assert.That(planner.GetRole(reserve, fleetEmergency: false).IsLastStand, Is.True, "No capture or raid: only defend, guard or fight locally.");

            planner.Reconcile(ships);
            planner.Allocate(ships, new HashSet<string>(), stationPressure: false, now: 2f + EnemyLastStandLatch.SECONDS);
            Assert.That(planner.IsLastStand, Is.False);
            Assert.That(planner.Groups.Single().IsCaptureDetachment, Is.True, "After the latch the fleet expands again.");
        }

        // W47 AllyCombined: a published combined zone strike sends an idle allied main force to its staging point; a main
        // force under station pressure ignores it.
        [Test]
        public void AllyZoneStrike_IdleAllySendsItsForceAndAPressedOneIgnoresIt()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            var zones = new ZoneSource(roster, new[] { TestPlayers.Enemy }, Vector3.right * 100f);
            var pressure = new EnemyStationPressureTracker();
            var builder = CreateContextBuilder(new ShipService(), null, Array.Empty<IEnemyCaptureObjectiveSource>(),
                new EntityLocator(), null, roster, null, new TeamIntelRegistry(), null,
                roster.Get(TestPlayers.Enemy), null, new TestHazards(), zones, null, pressure, null);
            Vector3 staging = Vector3.forward * 2000f;
            float now = BattleClock.CurrentElapsed;
            builder.TeamCooperation.PublishStrike(TestPlayers.Enemy, CombatForce(100f, 10f), PlayerId.None,
                Vector3.zero, true, now);
            builder.TeamCooperation.RequestZoneStrike(TestPlayers.SecondEnemy, "zone:1", Vector3.zero, staging,
                new ForceComposition(), committed: false, now: now);

            EnemyTeamRequest request = builder.ZoneStrike.Select(null, EnemyStrategicState.CaptureZone, now);

            Assert.That(request, Is.Not.Null, "The idle main force answers.");
            Assert.That(request.Marker.Type, Is.EqualTo(TacticalMarkerType.Defend), "It attack-moves there.");
            Assert.That(request.Marker.Point, Is.EqualTo(staging));
            Assert.That(request.Reason, Is.Not.Null, "Answering a team request keeps the force out of the zone pool.");

            pressure.Update(1, 100f, 100f, 0f, visibleThreatId: 9);
            pressure.Update(1, 40f, 100f, 1f, visibleThreatId: 9);
            Assert.That(pressure.HasPressure, Is.True);
            Assert.That(builder.ZoneStrike.Select(null, EnemyStrategicState.CaptureZone, BattleClock.CurrentElapsed), Is.Null,
                "Own station defence comes first.");
        }

        [Test]
        public void AssaultGate_CountsZonesHeldByTheWholeTeam()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            PlayerId[] owners =
            {
                TestPlayers.Enemy, TestPlayers.Enemy, TestPlayers.SecondEnemy, TestPlayers.Human, TestPlayers.Human
            };
            var zones = new ZoneSource(roster, owners, Vector3.right * 100f, Vector3.right * 200f,
                Vector3.right * 300f, Vector3.right * 400f, Vector3.right * 500f);
            var builder = CreateContextBuilder(new ShipService(), null, Array.Empty<IEnemyCaptureObjectiveSource>(),
                new EntityLocator(), null, roster, null, new TeamIntelRegistry(), null,
                roster.Get(TestPlayers.Enemy), null, new TestHazards(), zones, null,
                new EnemyStationPressureTracker(), null);
            int teamHeld = builder.TeamZones.CountTeamHeldZones(out bool hasZoneMajority);

            Assert.That(teamHeld, Is.EqualTo(3), "Zones of an allied AI count toward the gate.");
            Assert.That(hasZoneMajority, Is.True, "Three of five zones held by the team is a majority.");
        }

        [Test]
        public void SquadronCapture_SiteBesideAnAlliedBaseIsTakenAfterOtherFreeSites()
        {
            Vector3 besideAlly = new Vector3(100f, 0f, 0f);
            Vector3 free = new Vector3(-100f, 0f, 0f);
            var wing = new FakeSquadron(1, TestPlayers.Enemy);
            var assignments = new EnemySquadronCaptureAssignments();
            assignments.AddTarget(besideAlly);
            assignments.AddTarget(free);
            assignments.DeprioritizeNear(new Vector3(150f, 0f, 0f), 100f);

            assignments.Assign(new ISquadronFacade[] { wing });

            Assert.That(assignments.TryGetTarget(wing, out Vector3 target), Is.True);
            Assert.That(target, Is.EqualTo(free));

            var onlyBesideAlly = new EnemySquadronCaptureAssignments();
            onlyBesideAlly.AddTarget(besideAlly);
            onlyBesideAlly.DeprioritizeNear(new Vector3(150f, 0f, 0f), 100f);
            onlyBesideAlly.Assign(new ISquadronFacade[] { wing });

            Assert.That(onlyBesideAlly.TryGetTarget(wing, out target), Is.True, "It is still taken when nothing else is free.");
            Assert.That(target, Is.EqualTo(besideAlly));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CaptureSelection_RejectsAnOutmatchedApproachForCenterAndOrdinaryRelay(bool isCenter)
        {
            var (builder, weak, _, _) = CaptureProbeBuilder(isCenter: isCenter);
            (builder.Group.OwnShips)
                .Add(weak);
            Assert.That(builder.TryBuildShipForce(weak, builder.Group.OwnForce), Is.True);

            EnemyCaptureObjective objective = SelectCapture(builder, BattleClock.CurrentElapsed);

            Assert.That(objective, Is.Null);
        }

        private static (EnemyStrategicContextBuilder Builder, FakeShip Weak, FakeShip Strong, FakeShip Slower)
            CaptureProbeBuilder(bool withMine = false, bool isCenter = false, float hostileStrength = 0f,
                bool defended = true, bool forPlanner = false)
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            var locator = new EntityLocator();
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Capital] = 10f;
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            UnitTypeId type = UnitTypeId.Ship(TestUnits.VENATOR);
            profiles.Add(type, new UnitCombatProfile(ShipClass.Capital, 100f, 0f, damage, damage,
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));
            locator.AddEntity(new FakeEntity(new FakeHealthModel(null) { Hull = 1f, Shields = 0f }, TestPlayers.Enemy, 1));
            locator.AddEntity(new FakeEntity(new FakeHealthModel(null) { Hull = 10000f, Shields = 0f }, TestPlayers.Enemy, 2));
            locator.AddEntity(new FakeEntity(new FakeHealthModel(null) { Hull = 10000f, Shields = 0f }, TestPlayers.Enemy, 3));
            var intel = new TeamIntelRegistry();
            if (defended)
            {
                intel.Get(roster.Get(TestPlayers.Enemy).Team).Report(new HostileSighting(4, type, TestPlayers.Human,
                    new FormationPoint(0f, 0f), 100f, 0f, 1f, BattleClock.CurrentElapsed));
            }
            // Candidates are already inside the zone; no navigation, station, raid or retreat query is needed.
            // The planner also asks for the home station and zone, so its fixture has production and a zone system.
            var builder = CreateContextBuilder(new ShipService(), forPlanner ? new WithdrawalZones() : null, withMine
                    ? SiteObjectives(new SiteSource(new CaptureSiteStub(Vector3.zero)), roster)
                    : Array.Empty<IEnemyCaptureObjectiveSource>(),
                locator, null, roster, catalog, intel, forPlanner ? new VisionService(roster, false, () => 0f) : null,
                roster.Get(TestPlayers.Enemy), forPlanner ? new WithdrawalProduction() : null, new TestHazards(),
                new ZoneSource(roster, isCenter ? 0 : -1, Vector3.zero) { HostileStrength = hostileStrength },
                null, new EnemyStationPressureTracker(), null);
            return (builder, new FakeShip(Vector3.zero, 1) { NavigationSpeed = 3f },
                new FakeShip(Vector3.zero, 2) { NavigationSpeed = 2f },
                new FakeShip(Vector3.zero, 3) { NavigationSpeed = 1f });
        }

        /// <summary>
        /// One zone at the origin, optionally held by a defender only the strong ships beat. The weak ship stands
        /// far away, so the nearest ship to the zone is a strong one.
        /// </summary>
        private static (EnemyShipTaskGroupPlanner Planner, EnemyStrategicContextBuilder Builder, FakeOrderService Orders,
            FakeShip Weak, FakeShip Strong, FakeShip Second) AllocationPlanner(bool defended,
                IEnemyHeroShips heroShips = null)
        {
            var (builder, weak, strong, second) = CaptureProbeBuilder(defended: defended, forPlanner: true);
            weak.WorldPosition = Vector3.right * 5000f;
            var orders = new FakeOrderService();
            var planner = new EnemyShipTaskGroupPlanner(builder, new EnemyStrategicDecisionModel(),
                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance), orders,
                UnlimitedFocusFireSlots.Instance, TestHitAndRunSettings.OFF, heroShips ?? new TestHeroShips());
            return (planner, builder, orders, weak, strong, second);
        }

        // P1 (battle 145834): the gather zone was the allocator's first unfilled zone, re-picked every cycle.
        [Test]
        public void GatherZone_IsKeptWhileItStaysOpenAndUnfilled()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster),
                new SiteSource(), new TestHazards());
            FakeOrderService orders = new FakeOrderService();
            var planner = new EnemyShipTaskGroupPlanner(builder, new EnemyStrategicDecisionModel(),
                new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance), orders,
                UnlimitedFocusFireSlots.Instance, TestHitAndRunSettings.OFF, new TestHeroShips());
            EnemyZoneObjective Zone(string id, bool held = false)
            {
                var zone = new EnemyZoneObjective();
                zone.Reset(id, false, false, 500f, 30f, 0, null, isHeld: held);
                return zone;
            }
            var zones = new List<EnemyZoneObjective> { Zone("a"), Zone("b") };
            float hold = EnemyTargetCommitment.MIN_TARGET_SECONDS;

            Assert.That(planner.SelectGatherZone(zones, 0, 0f), Is.EqualTo(0));
            Assert.That(planner.SelectGatherZone(zones, 1, hold * 3f), Is.EqualTo(0),
                "The allocator's new first unfilled zone does not replace an open kept one.");

            zones[0] = Zone("a", held: true);
            Assert.That(planner.SelectGatherZone(zones, 1, hold * 3f + 1f), Is.EqualTo(1),
                "A gather zone the team took is replaced at once.");
            Assert.That(planner.SelectGatherZone(zones, EnemyZoneAllocator.RESERVE, hold * 4f), Is.EqualTo(1));
        }

        [Test]
        public void TaskGroups_EveryShipJoinsTheReserveWhereverItIs()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster),
                new SiteSource(), new TestHazards());
            FakeOrderService orders = new FakeOrderService();
            EnemyShipTaskGroupPlanner planner = new EnemyShipTaskGroupPlanner(builder,
                new EnemyStrategicDecisionModel(), new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance), orders,
                UnlimitedFocusFireSlots.Instance, TestHitAndRunSettings.OFF, new TestHeroShips());
            IShipEntity[] ships =
            {
                new FakeShip(Vector3.zero, 1) { CurrentOrder = UnitOrderType.Attack },
                new FakeShip(Vector3.right * 5000f, 2) { CurrentOrder = UnitOrderType.Attack }
            };

            planner.Reconcile(ships);

            EnemyShipTaskGroup reserve = planner.Groups.Single();
            Assert.That(reserve.IsMainForce, Is.True, "No ship forms a group of its own: far ships gather with the reserve.");
            Assert.That(reserve.Ships, Is.EquivalentTo(ships));
            planner.Reconcile(ships);
            Assert.That(planner.Groups.Single(), Is.SameAs(reserve));
        }

        [Test]
        public void TaskGroups_ReserveDropsDestroyedShips()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster),
                new SiteSource(), new TestHazards());
            FakeOrderService orders = new FakeOrderService();
            var planner = new EnemyShipTaskGroupPlanner(builder,
                new EnemyStrategicDecisionModel(), new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance), orders,
                UnlimitedFocusFireSlots.Instance, TestHitAndRunSettings.OFF, new TestHeroShips());
            EnemyShipTaskGroup reserve = planner.Groups.Single();
            IShipEntity[] ships = {
                new FakeShip(Vector3.zero, 1),
                new FakeShip(Vector3.right * 5000f, 2),
                new FakeShip(Vector3.right * 5010f, 3)
            };

            planner.Reconcile(ships, stationPressure: true);

            Assert.That(planner.Groups.Single(), Is.SameAs(reserve));
            Assert.That(reserve.Ships, Is.EquivalentTo(ships));

            planner.Reconcile(Array.Empty<IShipEntity>());

            Assert.That(planner.Groups.Single(), Is.SameAs(reserve));
            Assert.That(reserve.Ships, Is.Empty);
            IShipEntity replacement = new FakeShip(Vector3.zero, 4);
            planner.Reconcile(new[] { replacement });
            Assert.That(planner.Groups.SelectMany(group => group.Ships), Is.EqualTo(new[] { replacement }));
        }

        [Test]
        public void TaskGroups_MainForceRecruitsDistantShipsAndKeepsMembershipWhileRallying()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, new ZoneSource(roster),
                new SiteSource(), new TestHazards());
            FakeOrderService orders = new FakeOrderService();
            var planner = new EnemyShipTaskGroupPlanner(builder,
                new EnemyStrategicDecisionModel(), new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance), orders,
                UnlimitedFocusFireSlots.Instance, TestHitAndRunSettings.OFF, new TestHeroShips());
            var ships = Enumerable.Range(1, 6).Select(id => (IShipEntity)new FakeShip(
                Vector3.right * id * 2000f, id) { CurrentOrder = UnitOrderType.Attack }).ToList();

            planner.Reconcile(ships);
            Assert.That(planner.Groups.Count, Is.EqualTo(1));
            EnemyShipTaskGroup main = planner.Groups[0];
            Assert.That(main.IsMainForce, Is.True);
            Assert.That(main.Ships, Is.EquivalentTo(ships));
            ships.Add(new FakeShip(Vector3.left * 10000f, 7) { CurrentOrder = UnitOrderType.Attack });
            planner.Reconcile(ships);
            Assert.That(planner.Groups.Single(), Is.SameAs(main));
            Assert.That(main.Ships, Is.EquivalentTo(ships));
        }

        [Test]
        public void CaptureSelection_SkipsAnotherGroupsReservedObjective()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 10f, Vector3.right * 100f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            EnemyCaptureObjective first = SelectCapture(builder);
            builder.Capture.ReservedCaptureObjectives = new HashSet<string> { first.Id };

            Assert.That(SelectCapture(builder).Position, Is.EqualTo(Vector3.right * 100f));
        }

        [Test]
        public void CaptureSelection_ReservedObjectiveRemainsDistinctFromNoViableObjective()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            ZoneSource zones = new ZoneSource(roster, Vector3.right * 10f);
            EnemyStrategicContextBuilder builder = CaptureBuilder(roster, zones, new SiteSource(), new TestHazards());
            string objectiveId = SelectCapture(builder).Id;
            builder.Capture.ReservedCaptureObjectives = new HashSet<string> { objectiveId };

            for (int i = 0; i < 10; i++)
            {
                Assert.That(SelectCapture(builder, i), Is.Null);
                Assert.That(builder.CaptureReservedByOtherGroup, Is.True);
            }
            zones.Zones[0].Restore(TestPlayers.Enemy, PlayerId.None, 0f, false);
            Assert.That(SelectCapture(builder, 10f), Is.Null);
            Assert.That(builder.CaptureReservedByOtherGroup, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CaptureZone_CapitalCapturesUnlessItsClearanceFails(bool blocked)
        {
            var scout = new FakeShip(Vector3.zero, 1) { NavigationRadius = 5f };
            var capital = new FakeShip(Vector3.zero, 2) { NavigationRadius = 100f };
            var objective = new EnemyCaptureObjective("center", EnemyCaptureObjectiveType.ReinforcementZone,
                PlayerId.None, Vector3.right * 500f, 50f, 0f);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            executor.Execute(new EnemyStrategicDecision("test", EnemyStrategicState.CaptureZone, 2),
                Context(new IShipEntity[] { capital, scout }, captureObjective: objective,
                    isPointClear: (point, radius) => !blocked || radius < 100f));

            OrderCall capture = orders.Calls.Single(call => call.Receivers.Any(ship => ship.Id == scout.EntityId));
            OrderCall escort = orders.Calls.Single(call => call.Receivers.Any(ship => ship.Id == capital.EntityId));
            Assert.That(capture.Point, Is.EqualTo(objective.Position));
            Assert.That(Vector3.Distance(escort.Point, objective.Position), Is.EqualTo(blocked ? 150f : 0f));
            Assert.That(orders.Calls.Count, Is.EqualTo(blocked ? 2 : 1));
            Assert.That(capture.Receivers.Count, Is.EqualTo(blocked ? 1 : 2));
        }

[Test]
        public void CaptureZone_CapitalUsesClearInteriorSampleAndRejoinsAfterPerimeterOrder()
        {
            var scout = new FakeShip(Vector3.zero, 1) { NavigationRadius = 5f };
            var capital = new FakeShip(Vector3.zero, 2) { NavigationRadius = 100f };
            var objective = new EnemyCaptureObjective("center", EnemyCaptureObjectiveType.ReinforcementZone,
                PlayerId.None, Vector3.right * 500f, 50f, 0f);
            var orders = new FakeOrderService();
            var executor = new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance);
            var decision = new EnemyStrategicDecision("test", EnemyStrategicState.CaptureZone, 2);
            bool blocked = true;
            var context = Context(new IShipEntity[] { capital, scout }, captureObjective: objective,
                isPointClear: (point, radius) => radius < 100f ||
                    !blocked && point.x > objective.Position.x);
            executor.Execute(decision, context);
            capital.CurrentOrder = UnitOrderType.AttackMove;
            scout.CurrentOrder = UnitOrderType.AttackMove;
            orders.Calls.Clear();
            blocked = false;

            executor.Execute(decision, context);

            Assert.That(orders.Calls.Single().Receivers.Single().Id, Is.EqualTo(capital.EntityId));
            Assert.That(orders.Calls.Single().Point, Is.EqualTo(objective.Position + Vector3.right * 25f));
        }

        [Test]
        public void CaptureSelection_CapitalClearanceDoesNotBlockSmallCapturer()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            Vector3 center = Vector3.right * 100f;
            var obstacles = new RetreatObstacleProvider();
            obstacles.Contacts.Add(new ObstacleContact(center + Vector3.forward * 30f, 5f, false));
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(obstacles, hazards, new OfflineSession(PlayerId.None),
                new BattleClock(null));
            try
            {
                var builder = CaptureBuilder(roster, new ZoneSource(roster, center), new SiteSource(), hazards, navigation);
                var ships = builder.Group.OwnShips;
                ships.Clear();
                ships.Add(new FakeShip(Vector3.zero, 1) { NavigationRadius = 5f });
                ships.Add(new FakeShip(Vector3.zero, 2) { NavigationRadius = 100f });
                Assert.That(navigation.IsPositionClear(center, 100f, false), Is.False);
                Assert.That(SelectCapture(builder).Position, Is.EqualTo(center));
                obstacles.Contacts.Add(new ObstacleContact(center, 30f, false));
                Assert.That(SelectCapture(builder), Is.Null, "Static obstacles still block the small capturer.");
            }
            finally { navigation.Dispose(); }
        }

        [Test]
        public void CaptureSelection_IgnoresOwnDestinationReservationButKeepsObstacleRejection()
        {
            PlayerRoster roster = TestPlayers.CreateDuel();
            Vector3 center = Vector3.right * 100f;
            var obstacles = new RetreatObstacleProvider();
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(obstacles, hazards, new OfflineSession(PlayerId.None),
                new BattleClock(null));
            try
            {
                var builder = CaptureBuilder(roster, new ZoneSource(roster, center), new SiteSource(), hazards, navigation);
                var ships = builder.Group.OwnShips;
                ((FakeShip)ships[0]).WorldPosition = Vector3.zero;
                var range = new Vector2Range();
                Type rangeType = range.GetType().BaseType;
                rangeType.GetField("<Min>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(range, Vector2.one * -250f);
                rangeType.GetField("<Max>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(range, Vector2.one * 250f);
                var traveler = new NavigationRetreatFacade(navigation, range);
                traveler.Retreat(center);

                Assert.That(navigation.IsPositionClear(center, 5f), Is.False);
                Assert.That(SelectCapture(builder).Position, Is.EqualTo(center));
                obstacles.Contacts.Add(new ObstacleContact(center, 30f, false));
                Assert.That(SelectCapture(builder), Is.Null);
            }
            finally { navigation.Dispose(); }
        }

        [Test]
        public void UnseenEstimate_OpeningWithoutHostileContact_AppliesNoUnscoutedPenalty()
        {
            var clock = new BattleClock(null);
            var ownShipObject = new GameObject("Own ship");
            var enemyBaseObject = new GameObject("Enemy base");
            var gameData = new BattleSession { Battle = SkirmishPreset.Default(TestGameDefaults.Load()) };
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(new RetreatObstacleProvider(), hazards,
                new OfflineSession(PlayerId.None), clock);
            try
            {
                clock.Restore(30f);
                PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
                var entities = new EntityLocator();
                var ownShipEntity = new FakeEntity(new FakeHealthModel(ownShipObject.transform), TestPlayers.Enemy, 1);
                var enemyBase = new FakeEntity(new FakeHealthModel(enemyBaseObject.transform), TestPlayers.Human, 2)
                {
                    IsUnit = false,
                    IsBase = true
                };
                entities.AddEntity(ownShipEntity);
                entities.AddEntity(enemyBase);

                var ship = new FakeShip(Vector3.zero, ownShipEntity.Id);
                var zones = new ZoneSource(roster);
                var builder = CreateContextBuilder(
                    new ShipService(), new WithdrawalZones(), Array.Empty<IEnemyCaptureObjectiveSource>(),
                    entities, gameData, roster, VenatorCatalog(),
                    new TeamIntelRegistry(), new VisionService(roster, false, () => 0f),
                    roster.Get(TestPlayers.Enemy), new WithdrawalProduction(), hazards, zones,
                    navigation, new EnemyStationPressureTracker(), CreateRecovery(roster, zones));

                EnemyStrategicContext context = builder.Build(new IShipEntity[] { ship });

                Assert.That(context.UnseenInvestment, Is.Zero);
                Assert.That(context.Snapshot.FleetRaw, Is.EqualTo(context.VisibleAdvantage).Within(0.001f));
            }
            finally
            {
                clock.Restore(0f);
                navigation.Dispose();
                UnityEngine.Object.DestroyImmediate(ownShipObject);
                UnityEngine.Object.DestroyImmediate(enemyBaseObject);
            }
        }

        [Test]
        public void UnseenEstimate_LargeHostileIncomeNoShipsSeen_NeverDropsBelowHalfVisibleAdvantage()
        {
            var clock = new BattleClock(null);
            var ownShipObject = new GameObject("Own ship");
            var enemyBaseObject = new GameObject("Enemy base");
            var gameData = new BattleSession { Battle = SkirmishPreset.Default(TestGameDefaults.Load()) };
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(new RetreatObstacleProvider(), hazards,
                new OfflineSession(PlayerId.None), clock);
            try
            {
                clock.Restore(200f);
                PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
                var entities = new EntityLocator();
                var ownShipEntity = new FakeEntity(new FakeHealthModel(ownShipObject.transform), TestPlayers.Enemy, 1);
                var enemyBase = new FakeEntity(new FakeHealthModel(enemyBaseObject.transform), TestPlayers.Human, 2)
                {
                    IsUnit = false,
                    IsBase = true
                };
                entities.AddEntity(ownShipEntity);
                entities.AddEntity(enemyBase);

                var intelRegistry = new TeamIntelRegistry();
                HostileIntelModel intel = intelRegistry.Get(roster.Get(TestPlayers.Enemy).Team);
                intel.ReportMine(new HostileSighting(99, default, TestPlayers.Human,
                    new FormationPoint(100f, 100f), 100f, 0f, 1f, 100f, income: 500f));

                var ship = new FakeShip(Vector3.zero, ownShipEntity.Id);
                var zones = new ZoneSource(roster);
                var builder = CreateContextBuilder(
                    new ShipService(), new WithdrawalZones(), Array.Empty<IEnemyCaptureObjectiveSource>(),
                    entities, gameData, roster, VenatorCatalog(),
                    intelRegistry, new VisionService(roster, false, () => 0f),
                    roster.Get(TestPlayers.Enemy), new WithdrawalProduction(), hazards, zones,
                    navigation, new EnemyStationPressureTracker(), CreateRecovery(roster, zones));

                EnemyStrategicContext context = builder.Build(new IShipEntity[] { ship });

                Assert.That(context.UnseenInvestment, Is.LessThanOrEqualTo(500f));
                Assert.That(context.Snapshot.FleetRaw, Is.GreaterThanOrEqualTo(context.VisibleAdvantage * 0.5f - 0.001f));
            }
            finally
            {
                clock.Restore(0f);
                navigation.Dispose();
                UnityEngine.Object.DestroyImmediate(ownShipObject);
                UnityEngine.Object.DestroyImmediate(enemyBaseObject);
            }
        }

        // Capture-presence counts no longer gate the center; known defenders the group cannot beat make it gather
        // (Assemble) and call reinforcements instead of dropping the center.
        [TestCase(2, 0, 1.0f, false)]
        [TestCase(1, 2, 1.5f, false)]
        [TestCase(1, 0, 1.5f, true)]
        public void CenterCapture_ReinforcesWhenKnownDefendersOutmatchTheGroup(
            int ownShipsCount, int ownSquadronsCount, float hostileStrength, bool knownDefender)
        {
            var objects = new List<GameObject>();
            var gameData = new BattleSession { Battle = SkirmishPreset.Default(TestGameDefaults.Load()) };
            var hazards = new TestHazards();
            var navigation = new ShipNavigationService(new RetreatObstacleProvider(), hazards,
                new OfflineSession(PlayerId.None), new BattleClock(null));
            try
            {
                PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
                var entities = new EntityLocator();
                Vector3 center = new Vector3(0f, 0f, 0f);
                var zones = new ZoneSource(roster, mainIndex: 0, center) { HostileStrength = hostileStrength };
                var ships = new List<IShipEntity>();
                for (int i = 0; i < ownShipsCount; i++)
                {
                    var shipObj = new GameObject($"AI Ship {i}");
                    shipObj.transform.position = center;
                    objects.Add(shipObj);
                    var shipEntity = new FakeEntity(new FakeHealthModel(shipObj.transform), TestPlayers.Enemy, i + 1);
                    entities.AddEntity(shipEntity);
                    ships.Add(new FakeShip(center, shipEntity.Id));
                }
                for (int i = 0; i < ownSquadronsCount; i++)
                {
                    var wingObj = new GameObject($"AI Wing {i}");
                    wingObj.transform.position = center;
                    objects.Add(wingObj);
                    var wingEntity = new FakeEntity(new FakeHealthModel(wingObj.transform) { ShipClass = ShipClass.Fighter },
                        TestPlayers.Enemy, 100 + i)
                    {
                        UnitTypeId = UnitTypeId.Squadron(TestUnits.VULTURE)
                    };
                    entities.AddEntity(wingEntity);
                }

                // Own wings in the zone fight beside the group, so the catalog rates them too.
                UnitCombatProfileCatalog catalog = VenatorCatalog();
                ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog))
                    .Add(UnitTypeId.Squadron(TestUnits.VULTURE), Rated(ShipClass.Fighter, 100f, 10f));
                var intel = new TeamIntelRegistry();
                if (knownDefender)
                {
                    intel.Get(roster.Get(TestPlayers.Enemy).Team).Report(new HostileSighting(500,
                        UnitTypeId.Ship(TestUnits.VENATOR), TestPlayers.Human, new FormationPoint(0f, 0f), 100f, 0f, 1f,
                        BattleClock.CurrentElapsed));
                }

                var builder = CreateContextBuilder(
                    new ShipService(), new WithdrawalZones(), Array.Empty<IEnemyCaptureObjectiveSource>(),
                    entities, gameData, roster, catalog,
                    intel, new VisionService(roster, false, () => 0f),
                    roster.Get(TestPlayers.Enemy), new WithdrawalProduction(), hazards, zones,
                    navigation, new EnemyStationPressureTracker(), CreateRecovery(roster, zones));
                var ownShipsField = builder.Group.OwnShips;
                ownShipsField.AddRange(ships);

                EnemyCaptureObjective selected = SelectCapture(builder, BattleClock.CurrentElapsed);

                Assert.That(selected == null, Is.EqualTo(knownDefender),
                    "Presence alone never blocks the center; an outmatching defender makes the group gather.");
                Assert.That(builder.Capture.AssembleArea,
                    Is.EqualTo(knownDefender ? 0 : -1), "A center the group cannot beat is its assembly target.");
            }
            finally
            {
                navigation.Dispose();
                foreach (GameObject obj in objects)
                {
                    UnityEngine.Object.DestroyImmediate(obj);
                }
            }
        }

        private static EnemyStrategicContextBuilder CaptureBuilder(PlayerRoster roster,
            ZoneSource zones, SiteSource sites, TestHazards hazards, IShipNavigationService navigation = null,
            IEnemyCaptureObjectiveSource[] sources = null)
        {
            EntityLocator locator = new EntityLocator();
            EnemyStrategicContextBuilder builder = CreateContextBuilder(
                null, null, sources ?? SiteObjectives(sites, roster), locator, null, roster, null,
                new TeamIntelRegistry(), new VisionService(roster, false, () => 0f),
                roster.Get(TestPlayers.Enemy), null, hazards, zones,
                navigation, new EnemyStationPressureTracker(), CreateRecovery(roster, zones));
            List<IShipEntity> ships = builder.Group.OwnShips;
            foreach (ReinforcementZone zone in zones.Zones)
            {
                ships.Add(new FakeShip(zone.Center, ships.Count + 1));
            }

            foreach (ICaptureSite site in sites.Sites)
            {
                ships.Add(new FakeShip(site.Center, ships.Count + 1));
            }

            return builder;
        }

        private static EnemyStrategicContextBuilder CreateContextBuilder(
            IShipService ships, IReinforcementZonesSystem reinforcementZones,
            IReadOnlyList<IEnemyCaptureObjectiveSource> captureSources, IEntityLocator entities, IGameModelObserver game,
            PlayerRoster roster, UnitCombatProfileCatalog catalog, TeamIntelRegistry intel, IVisionService vision,
            PlayerSlot owner, IProductionAccess production, IHazardService hazards, IReinforcementZoneSource zones,
            IShipNavigationService navigation, EnemyStationPressureTracker pressure, EnemyRecoveryAnchor recovery,
            AiWorldSnapshot snapshot = null)
        {
            snapshot ??= new AiWorldSnapshot(entities);
            // The team picture rates every sighted ship cluster (W37), so the default catalog profiles the Venator.
            catalog ??= VenatorCatalog();
            zones ??= new ZoneSource(roster);
            return new EnemyStrategicContextBuilder(ships, reinforcementZones, captureSources, entities, game, roster,
                new ForceCompositionBuilder(entities, catalog, snapshot), intel, vision, owner, production, hazards, zones,
                navigation, pressure, recovery, snapshot, new TeamAiPictureRegistry(intel, roster, zones, catalog, snapshot), new EnemyFactionModel(null, null),
                new PlayerRegistry(), new TestMap());
        }

        // Profiles the default FakeEntity ship type so Build() does not load ship assets.
        private static UnitCombatProfileCatalog VenatorCatalog()
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Capital] = 10f;
            profiles.Add(UnitTypeId.Ship(TestUnits.VENATOR), new UnitCombatProfile(ShipClass.Capital, 100f, 0f, damage,
                damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));
            return catalog;
        }

        private static EnemyRecoveryAnchor CreateRecovery(PlayerRoster roster, ZoneSource zones = null)
        {
            var locator = new EntityLocator();
            return new EnemyRecoveryAnchor(null, zones ?? new ZoneSource(roster), roster, locator, null, null,
                new TeamIntelRegistry(), roster.Get(TestPlayers.Enemy), null, new EnemyStationPressureTracker(),
                new AiWorldSnapshot(locator));
        }

        private static EnemyCaptureObjective SelectCapture(EnemyStrategicContextBuilder builder, float now = 0f)
        {
            RefreshTeamPicture(builder, now);
            return builder.Capture.SelectCaptureObjective(Vector3.zero, now, false);
        }

        private static void RefreshTeamPicture(EnemyStrategicContextBuilder builder, float now)
        {
            var picture = (TeamAiPicture)typeof(EnemyStrategicContextBuilder)
                .GetField("_teamPicture", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(builder);
            picture.Refresh(now);
        }

        private static ForceComposition CombatForce(float hull, float capitalDps, float fighterDps = 0f,
            ShipClass shipClass = ShipClass.Capital)
        {
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Capital] = capitalDps;
            damage[(int)ShipClass.Fighter] = fighterDps;
            var force = new ForceComposition();
            force.AddNew(new UnitCombatProfile(shipClass, hull, 0f, damage, damage,
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()), false);
            return force;
        }

        private static EnemyStrategicContext Context(IReadOnlyList<IShipEntity> ships,
            IEntity fleetTarget = null, IEntity ownBase = null, IEntity defenseTarget = null,
            EnemyCaptureObjective captureObjective = null, Vector3? retreatAnchor = null,
            bool hasSafeRetreat = true,
            IReadOnlyDictionary<IShipEntity, ForceComposition> shipForces = null,
            IReadOnlyDictionary<IEntity, ForceComposition> targetForces = null,
            IEntity localThreatTarget = null,
            EnemyStationPressureTracker stationPressure = null,
            Func<Vector3, float, bool> isPointClear = null, IEntity captureBlockingFacility = null,
            Vector3? guardPosition = null, IEntity baseTarget = null, IReadOnlyList<IShipEntity> assaultCapitals = null,
            bool isEndGame = false)
        {
            if (ownBase != null && stationPressure == null)
            {
                stationPressure = new EnemyStationPressureTracker();
                stationPressure.Update(ownBase.Id, 100f, 100f, BattleClock.CurrentElapsed, defenseTarget == null ? 0 : defenseTarget.Id);
                if (defenseTarget != null)
                {
                    Vector3 threat = defenseTarget.GetFacade<IEntityTransformFacade>().Transform.position;
                    stationPressure.ObserveThreatPosition(threat.x, threat.y, threat.z);
                }
            }
            Dictionary<IShipEntity, IEntity> receivers = new Dictionary<IShipEntity, IEntity>();
            var defaultShipForces = new Dictionary<IShipEntity, ForceComposition>();
            foreach (IShipEntity ship in ships)
            {
                receivers.Add(ship, new FakeEntity(id: ship.EntityId, side: TestPlayers.Enemy,
                    health: new FakeHealthModel(null)));
                defaultShipForces.Add(ship, CombatForce(100f, 10f));
            }
            var defaultTargetForces = new Dictionary<IEntity, ForceComposition>();
            foreach (IEntity target in new[] { fleetTarget, defenseTarget, localThreatTarget, baseTarget })
            {
                if (target != null)
                {
                    defaultTargetForces[target] = new ForceComposition();
                }
            }

            EnemyStrategicSnapshot snapshot = new EnemyStrategicSnapshot(
                victoryCondition: BattleVictoryCondition.DestroyEnemyFleet, difficulty: EnemyAiDifficulty.UltraHard,
                ownShipCount: ships.Count, enemyShipCount: 0, ownedCapturableZoneCount: 0,
                fleetAdvantage: 1f, baseThreatRatio: 0f, hasCaptureTarget: true,
                hasEnemyBaseTarget: false, hasOwnBase: ownBase != null,
                hasSafeRetreat: hasSafeRetreat, isEndGame: isEndGame);
            EnemyCaptureObjective objective = captureObjective ?? new EnemyCaptureObjective(
                "relay-1", EnemyCaptureObjectiveType.ReinforcementZone, PlayerId.None,
                new Vector3(55f, 0f, -55f), 10f, 0f);
            return new EnemyStrategicContext(snapshot: snapshot, ships: ships,
                captureTarget: objective.Position, enemyFleetTarget: fleetTarget, enemyBaseTarget: baseTarget,
                assaultCapitals: assaultCapitals,
                ownBase: ownBase, receivers: receivers, captureObjective: objective,
                defenseTarget: defenseTarget, retreatAnchor: retreatAnchor,
                shipForces: shipForces ?? defaultShipForces, targetForces: targetForces ?? defaultTargetForces,
                localThreatTarget: localThreatTarget, stationPressure: stationPressure,
                isDefensePointClear: isPointClear ?? ((point, radius) => true),
                captureBlockingFacility: captureBlockingFacility, guardPosition: guardPosition);
        }

        /// <summary>
        /// Two strike ships and one other ship fight a hostile capital with an escort beside their own station. The
        /// capital is the hit-and-run target; the escort is the state's target.
        /// </summary>
        private sealed class StrikeScene : IDisposable
        {
            /// <summary>Every fight below advantage 100 counts as a bad straight fight; no reaction delay.</summary>
            public static readonly EnemyHitAndRunTuning TUNING =
                TestHitAndRunSettings.Create(straightFightAdvantage: 100f, minPhaseSeconds: 5f);

            private readonly GameObject _capitalView = new GameObject("Capital");
            private readonly GameObject _escortView = new GameObject("Escort");
            private readonly GameObject _stationView = new GameObject("Station");

            public FakeOrderService Orders { get; } = new FakeOrderService();
            public FakeShip[] Strikers { get; } = { new FakeShip(Vector3.zero, 1), new FakeShip(Vector3.right * 20f, 2) };
            public FakeShip Rest { get; } = new FakeShip(Vector3.right * 40f, 3);
            public FakeEntity Capital { get; }
            public FakeEntity Escort { get; }
            public FakeEntity Station { get; }
            public Vector3 SafePoint { get; } = new Vector3(-900f, 0f, 0f);
            public FakeStrikeSituation Situation { get; }
            /// <summary>Shield share every group ship reports in the next context.</summary>
            public float ShieldFraction { get; set; } = 1f;
            public long[] StrikerIds => Strikers.Select(ship => ship.EntityId).ToArray();

            public StrikeScene()
            {
                _capitalView.transform.position = new Vector3(400f, 0f, 0f);
                _escortView.transform.position = new Vector3(450f, 0f, 100f);
                _stationView.transform.position = new Vector3(-600f, 0f, 0f);
                Capital = new FakeEntity(new FakeHealthModel(_capitalView.transform) { Hull = 1000f, Shields = 0f },
                    TestPlayers.Human, 10) { WeaponRange = 500f };
                Escort = new FakeEntity(new FakeHealthModel(_escortView.transform) { Hull = 100f, Shields = 0f },
                    TestPlayers.Human, 11);
                Station = new FakeEntity(new FakeHealthModel(_stationView.transform), TestPlayers.Enemy, 12);
                Situation = new FakeStrikeSituation(Capital, SafePoint);
            }

            public EnemyStrategicDecision Decision(EnemyStrategicState state) =>
                new EnemyStrategicDecision("test", state, Strikers.Length + 1);

            /// <summary>The context of <paramref name="state"/>; any phase but Idle hands the strike ships to the cycle.</summary>
            public EnemyStrategicContext Context(EnemyStrategicState state, EnemyStrikePhase phase,
                FakeShip joined = null, FakeShip without = null)
            {
                var ships = new List<IShipEntity>();
                foreach (FakeShip striker in Strikers)
                {
                    if (striker != without)
                    {
                        ships.Add(striker);
                    }
                }

                ships.Add(Rest);
                if (joined != null)
                {
                    ships.Add(joined);
                }

                var targetForces = new Dictionary<IEntity, ForceComposition>
                {
                    [Capital] = CombatForce(1000f, 5f),
                    [Escort] = new ForceComposition()
                };
                bool defends = state == EnemyStrategicState.DefendBase;
                var shipForces = new Dictionary<IShipEntity, ForceComposition>();
                foreach (IShipEntity ship in ships)
                {
                    shipForces.Add(ship, ship == joined ? CombatForce(1000000f, 1000f) : CombatForce(100f, 10f));
                }

                EnemyStrategicContext context = EnemyUnitCommanderTests.Context(ships, shipForces: shipForces,
                    fleetTarget: state == EnemyStrategicState.HuntFleet ? Escort : null,
                    ownBase: defends ? Station : null, defenseTarget: defends ? Escort : null,
                    localThreatTarget: state == EnemyStrategicState.EngageLocal ? Escort : null,
                    targetForces: targetForces, guardPosition: new Vector3(-2000f, 0f, 0f));
                foreach (FakeEntity receiver in context.Receivers.Values)
                {
                    receiver.WeaponRange = 500f;
                    ((FakeHealthModel)receiver.Status).ShieldPercentage = ShieldFraction;
                }
                if (phase == EnemyStrikePhase.Idle)
                {
                    return context;
                }

                var rest = new List<IShipEntity>();
                foreach (IShipEntity ship in ships)
                {
                    if (Array.IndexOf(Strikers, ship) < 0)
                    {
                        rest.Add(ship);
                    }
                }

                context.SetStrikeCycle(phase, Capital, Strikers, SafePoint, rest);
                return context;
            }

            /// <summary>Ids of strike ships that received any order.</summary>
            public long[] OrderedStrikerIds() => Orders.Calls.SelectMany(call => call.Receivers)
                .Select(entity => entity.Id).Where(id => StrikerIds.Contains(id)).Distinct().ToArray();

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(_capitalView);
                UnityEngine.Object.DestroyImmediate(_escortView);
                UnityEngine.Object.DestroyImmediate(_stationView);
            }
        }

        /// <summary>A battle in which one hostile capital is the strike target and one safe point is always valid.</summary>
        private sealed class FakeStrikeSituation : IEnemyStrikeSituation
        {
            // Own ships: shields that regenerate and a cruise speed above the capital's.
            private static readonly UnitCombatProfile OWN = new UnitCombatProfile(ShipClass.Capital, 100f, 100f,
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>(), shieldRegen: 1f, speed: 40f);
            private static readonly UnitCombatProfile HOSTILE = new UnitCombatProfile(ShipClass.Capital, 1000f, 0f,
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>(), speed: 0.5f);

            private readonly IEntity _target;

            public Vector3 Point { get; set; }

            public FakeStrikeSituation(IEntity target, Vector3 point)
            {
                _target = target;
                Point = point;
            }

            public IEntity FindStrikeTarget(IEntity previous) => _target;
            public UnitCombatProfile GetProfile(IEntity unit) => unit == _target ? HOSTILE : OWN;

            public bool TryFindStrikeFallbackPoint(Vector3 origin, IEntity target, float shipRadius, out Vector3 point,
                out EnemyStrikeFallbackKind kind)
            {
                point = Point;
                kind = EnemyStrikeFallbackKind.HeldZone;
                return true;
            }

            public float GetHostileRepairPerSecond(IEntity target) => 0f;
            public bool IsUnderUnbeatableDefenses(IEntity target, ForceComposition group) => false;
            public bool IsRepairCovered(Vector3 point) => false;
            public bool CanTargetReach(IEntity target, Vector3 point) => false;
            public bool HasFieldRepairs(PlayerId player) => false;
        }

        private sealed class ZoneSource : IReinforcementZoneSource
        {
            public IReadOnlyList<ReinforcementZone> Zones { get; }
            public float SquadronCaptureWeight => 0.5f;
            public float HostileStrength { get; set; }
            public (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner) =>
                (0f, HostileStrength);

            public ZoneSource(PlayerRoster roster, params Vector3[] centers) : this(roster, -1, centers) { }

            /// <summary>Capturable zones that start owned by <paramref name="owners"/>, one per center.</summary>
            public ZoneSource(PlayerRoster roster, PlayerId[] owners, params Vector3[] centers)
            {
                List<ReinforcementZone> zones = new List<ReinforcementZone>();
                for (int i = 0; i < centers.Length; i++)
                {
                    zones.Add(new ReinforcementZone(new ZoneView(centers[i]),
                        TestPlayers.CreateLocalPlayer(roster),
                        new ReinforcementZoneModel(roster, owners[i], 10f, 1f, true), isMain: false));
                }

                Zones = zones;
            }

            public ZoneSource(PlayerRoster roster, int mainIndex, params Vector3[] centers)
            {
                List<ReinforcementZone> zones = new List<ReinforcementZone>();
                for (int i = 0; i < centers.Length; i++)
                {
                    zones.Add(new ReinforcementZone(new ZoneView(centers[i]),
                        TestPlayers.CreateLocalPlayer(roster),
                        new ReinforcementZoneModel(roster, PlayerId.None, 10f, 1f, true), isMain: i == mainIndex));
                }

                Zones = zones;
            }
        }

        private sealed class ZoneView : IReinforcementZoneComponent
        {
            public Vector3 Center { get; }
            public float Radius => 10f;
            public PlayerId StartingOwner => PlayerId.None;
            public bool IsCapturable => true;
            public float CaptureDuration => 10f;

            public ZoneView(Vector3 center) { Center = center; }

            public void SetVisibility(bool isVisible, bool showCaptureUi) { }

            public void Render(OwnerRelation owner, OwnerRelation capturer, float captureProgress, bool isContested,
                OwnerRelation contestingFirst = OwnerRelation.Neutral,
                OwnerRelation contestingSecond = OwnerRelation.Neutral) { }
        }

        private sealed class CaptureSiteStub : ICaptureSite
        {
            public CaptureSiteKind Kind { get; set; } = CaptureSiteKind.Mining;
            public int PointId { get; set; }
            public PlayerId Owner { get; set; } = PlayerId.None;
            public CaptureSiteState? FacilityState { get; set; }
            public CaptureSiteState State => FacilityState ??
                (Owner == PlayerId.None ? CaptureSiteState.Neutral : CaptureSiteState.Owned);
            public SiteFacilityType FacilityType => SiteFacilityType.Mining;
            public float CaptureProgress => 0f;
            public float ConstructionProgress => 0f;
            public Vector3 Center { get; }
            public Vector3 FacilityPosition => Center;
            public bool IsRevealed => true;
            public bool IsDiscovered => true;
            public float PointerHitDistance(Ray ray) => float.PositiveInfinity;
            public bool IsOperational => false;

            public CaptureSiteStub(Vector3 center) { Center = center; }

            public bool Contains(Vector3 position, float clearance = 0f) =>
                (position - Center).sqrMagnitude <= (10f + clearance) * (10f + clearance);
        }

        private static IEnemyCaptureObjectiveSource[] SiteObjectives(SiteSource sites, PlayerRoster roster,
            IEnemyEconomyObserver economy = null)
        {
            CaptureSiteData data = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
            return new IEnemyCaptureObjectiveSource[] {
                new EnemySiteObjectives(sites, sites, data, roster, roster.Get(TestPlayers.Enemy),
                    new AiWorldSnapshot(new EntityLocator()), null, LoadDockSettings(),
                    economy ?? new EnemyFactionModel(null, null))
            };
        }

        private static EnemyDockSettings LoadDockSettings()
        {
            EnemyDockSettings settings = AssetDatabase.LoadAssetAtPath<EnemyDockSettings>(
                "Assets/Settings/Data/AI/EnemyDockSettings.asset");
            Assert.That(settings, Is.Not.Null);
            return settings;
        }

        private sealed class MutableCaptureObjectiveSource : IEnemyCaptureObjectiveSource
        {
            public EnemyCaptureObjective Objective { get; set; }

            public void AddStrategicObjectives(List<EnemyCaptureObjective> objectives, HostileIntelModel intel)
            {
                if (Objective != null)
                {
                    objectives.Add(Objective);
                }
            }

            public void AddSquadronTargets(EnemySquadronCaptureAssignments assignments, HostileIntelModel intel) { }
        }

        private sealed class SiteSource : ICaptureSiteDirectory, ICaptureSitePresence
        {
            public event Action SitesChanged { add { } remove { } }
            public bool HostilePresent { get; set; }
            public IReadOnlyList<ICaptureSite> Sites { get; }

            public SiteSource(params ICaptureSite[] sites) { Sites = sites; }

            public bool HasHostileUnits(ICaptureSite site, PlayerId owner) => HostilePresent;

            public (float Friendly, float Hostile) GetTeamStrengths(ICaptureSite site, PlayerId owner) =>
                (0f, HostilePresent ? 1f : 0f);
        }

        // Every target offers the same ship cap and nobody holds a slot yet.
        private sealed class CappedFocusFireSlots : IFocusFireSlots
        {
            private readonly int _cap;

            public CappedFocusFireSlots(int cap) => _cap = cap;

            public event Action<IEntity> Changed { add { } remove { } }

            public int GetCap(IEntity target, bool isSquadron) => isSquadron ? FocusFireCaps.UNLIMITED : _cap;

            public int CountHolders(PlayerId team, IEntity target, bool isSquadron) => 0;

            public int FreeSlots(PlayerId team, IEntity target, bool isSquadron) => isSquadron ? int.MaxValue : _cap;

            public bool Holds(IEntity attacker, IEntity target) => false;

            public bool HasSlotFor(IEntity attacker, IEntity target) => true;

            public bool TryClaim(IEntity attacker, IEntity target) => throw new NotSupportedException();

            public void Release(long attackerId) => throw new NotSupportedException();

            public void CopyHeldTargets(List<IEntity> destination) => throw new NotSupportedException();
        }

        // A one-slot ship cap on every target, already held by one ship of the team.
        private sealed class HeldFocusFireSlots : IFocusFireSlots
        {
            private readonly long _holderId;

            public HeldFocusFireSlots(long holderId) => _holderId = holderId;

            public event Action<IEntity> Changed { add { } remove { } }

            public int GetCap(IEntity target, bool isSquadron) => isSquadron ? FocusFireCaps.UNLIMITED : 1;

            public int CountHolders(PlayerId team, IEntity target, bool isSquadron) => isSquadron ? 0 : 1;

            public int FreeSlots(PlayerId team, IEntity target, bool isSquadron) => isSquadron ? int.MaxValue : 0;

            public bool Holds(IEntity attacker, IEntity target) => attacker.Id == _holderId;

            public bool HasSlotFor(IEntity attacker, IEntity target) => attacker.Id == _holderId;

            public bool TryClaim(IEntity attacker, IEntity target) => throw new NotSupportedException();

            public void Release(long attackerId) => throw new NotSupportedException();

            public void CopyHeldTargets(List<IEntity> destination) => throw new NotSupportedException();
        }

        private sealed class FakeShip : IShipEntity
        {
            public PlayerId Owner => TestPlayers.Enemy;
            public Vector3 WorldPosition { get; set; }
            public float NavigationRadius { get; set; } = 5f;
            public float NavigationSpeed { get; set; } = 1f;
            public long EntityId { get; }
            public UnitOrderType CurrentOrder { get; set; }

            public FakeShip(Vector3 position, long id) { EntityId = id; WorldPosition = position; }
        }

        private sealed class FakeOrderService : IUnitOrderService
        {
            public event Action<UnitOrder> OrderIssued { add { } remove { } }

            public List<OrderCall> Calls { get; } = new List<OrderCall>();

            public void IssueMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) =>
                Record(UnitOrderAction.Move, receivers, point);

            public void IssueMove(IReadOnlyList<IEntity> receivers,
                IReadOnlyList<Vector3> destinations) =>
                Record(UnitOrderAction.Move, receivers,
                    destinations.Count > 0 ? destinations[0] : default);

            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, MovePace pace = MovePace.Formation) =>
                Record(UnitOrderAction.Attack, receivers, target: target);

            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target,
                IReadOnlyList<Vector3> offsets) =>
                Record(UnitOrderAction.Attack, receivers, target: target, offsets: offsets);

            public void IssueHardPointAttack(IReadOnlyList<IEntity> receivers, IEntity target,
                int hardPointId, MovePace pace = MovePace.Formation) =>
                Record(UnitOrderAction.Attack, receivers, target: target);

            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) =>
                Record(UnitOrderAction.AttackMove, receivers, point);

            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations) =>
                Record(UnitOrderAction.AttackMove, receivers, destinations[0], destinations: destinations);

            public void IssueStop(IReadOnlyList<IEntity> receivers) =>
                Record(UnitOrderAction.Stop, receivers);

            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly) =>
                Record(UnitOrderAction.Guard, receivers, target: friendly);

            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly,
                IReadOnlyList<Vector3> offsets) =>
                Record(UnitOrderAction.Guard, receivers, target: friendly, offsets: offsets);

            public void IssueWaypointMove(IReadOnlyList<IEntity> receivers,
                IReadOnlyList<Vector3> waypoints) =>
                Record(UnitOrderAction.WaypointMove, receivers);

            public void IssueHunt(IReadOnlyList<IEntity> receivers) =>
                Record(UnitOrderAction.Hunt, receivers);

            public void IssueRetreat(IReadOnlyList<IEntity> receivers) =>
                Record(UnitOrderAction.Retreat, receivers);

            public void IssueRetreat(IReadOnlyList<IEntity> receivers, Vector3 point) =>
                Record(UnitOrderAction.Retreat, receivers, point);

            private void Record(UnitOrderAction action, IReadOnlyList<IEntity> receivers,
                Vector3 point = default, IEntity target = null,
                IReadOnlyList<Vector3> offsets = null, IReadOnlyList<Vector3> destinations = null) =>
                Calls.Add(new OrderCall(action: action, receivers: receivers, point: point, target: target,
                    offsets: offsets, destinations: destinations));
        }

        private sealed class OrderCall
        {
            public UnitOrderAction Action { get; }
            public IReadOnlyList<IEntity> Receivers { get; }
            public Vector3 Point { get; }
            public IEntity Target { get; }
            public IReadOnlyList<Vector3> Offsets { get; }
            public IReadOnlyList<Vector3> Destinations { get; }

            public OrderCall(IReadOnlyList<IEntity> receivers, IEntity target,
                IReadOnlyList<Vector3> offsets, UnitOrderAction action, Vector3 point,
                IReadOnlyList<Vector3> destinations = null)
            {
                Action = action;
                Receivers = receivers;
                Point = point;
                Target = target;
                Offsets = offsets;
                Destinations = destinations;
            }
        }

        private sealed class NavigationRetreatFacade : IRetreatFacade, IShipNavigationAgent
        {
            private readonly ShipNavigationService _navigation;
            private readonly Vector2Range _range;
            public Vector3 WorldPosition => Vector3.zero;
            public Vector3 NavigationPosition => WorldPosition;
            public float NavigationHeight => 0f;
            public ShipHullSpan NavigationHullSpan => ShipHullSpan.Unbounded;
            public ShipHullSpan NavigationBaseHullSpan => ShipHullSpan.Unbounded;
            public float NavigationRadius => 5f;
            public float NavigationSpeed => 10f;
            public float NavigationCurrentSpeed => 0f;
            public float NavigationRotationSpeed => 90f;
            public bool IgnoresMapObstacles => false;
            public Vector3 Destination { get; private set; }

            public NavigationRetreatFacade(ShipNavigationService navigation, Vector2Range range)
            {
                _navigation = navigation;
                _range = range;
                _navigation.Register(this, WorldPosition);
            }

            public void Retreat(Vector3 destination)
            {
                Destination = _navigation.Plan(this, Vector3.right, destination, Array.Empty<ObstacleContact>(),
                    0.5f, NavigationRadius, _range).Destination;
            }
        }

        private sealed class RetreatObstacleProvider : IMapObstacleContactProvider
        {
            public List<ObstacleContact> Contacts { get; } = new List<ObstacleContact>();
            public float FloorHeight => float.NegativeInfinity;

            public void CopyContacts(List<ObstacleContact> destination)
            {
                destination.Clear();
                destination.AddRange(Contacts);
            }
        }

        private sealed class WithdrawalProduction : IProductionAccess
        {
            public bool CanProduce => true;
            public bool HasHostBase => true;
            public PlayerId ProductionHost => TestPlayers.Enemy;
            public bool TryGetProductionBase(out IEntity productionBase) { productionBase = null; return false; }
        }

        private sealed class WithdrawalZones : IReinforcementZonesSystem
        {
            public event Action OwnershipChanged { add { } remove { } }
            public void CopyOwnedCapturableZoneBounds(PlayerId owner, List<Bounds> destination) => destination.Clear();
            public int GetOwnedCapturableZoneCount(PlayerId owner) => 0;
            public bool TryGetDefaultZoneCenter(PlayerId owner, out Vector3 position) { position = default; return false; }
            public bool TryGetDefaultZoneExitPosition(PlayerId owner, Vector3 shipPosition, float shipRadius,
                out Vector3 position) { position = default; return false; }
            public bool TryGetCaptureTarget(PlayerId owner, Vector3 origin, out Vector3 position)
            { position = default; return false; }
        }

        private sealed class FakeEntity : IEntity, ICombatModifiersFacade, IUnitTypeFacade, IMiningFacilityFacade,
            INavigationFootprintFacade, IUnitCombatObserverFacade, IStationDurabilityFacade, IPlayerBaseFacade, ISecondStationFacade,
            IStructureKindFacade, IDefendPlatformTypeFacade, IUnitOrderObserverFacade, IAbilityCasterFacade
        {
            public DefendPlatformType Type { get; set; } = TestDefendPlatforms.TURBOLASER_SATELLITE;
            public UnitOrderType CurrentOrder { get; set; } = UnitOrderType.None;
            public IEntity AttackTarget { get; set; }
            public bool IsUnit { get; set; } = true;
            public bool IsDefendPlatform { get; set; }
            public StructureKind Kind => StructureKind.DefendPlatform;
            public int TypeId => 0;
            public bool IsMine { get; set; }
            public float GrossIncome { get; set; }
            public float BaseIncome => 0f;
            public bool IsBase { get; set; }
            public bool IsSecondStation { get; set; }
            public IRetreatFacade RetreatCommand { get; set; }
            public CombatModifiers Modifiers { get; } = new CombatModifiers();
            public UnitTypeId UnitTypeId { get; set; } = UnitTypeId.Ship(TestUnits.VENATOR);
            public long Id { get; }
            public IEntityStatus Status { get; }
            public PlayerId Owner { get; }
            public float NavigationRadius { get; set; } = 5f;
            public float MaximumDurability { get; set; }
            public float WeaponRange { get; set; }
            public float RadarRange => WeaponRange;
            public bool PicksStrikecraft { get; set; } = true;
            public IReadOnlyList<ShipAbilitySlot> Slots => Array.Empty<ShipAbilitySlot>();
            public Vector3 WorldPosition => Vector3.zero;
            public IEntity Entity => this;
            public IHealthModelObserver Health => (IHealthModelObserver)Status;
            public IEntity Target { get; set; }
            public IEntity TrackedWeaponTarget { get; set; }

            public bool IsAttacking(IEntity target) => Target == target || TrackedWeaponTarget == target;

            public FakeEntity(IHealthModelObserver health, PlayerId side, long id)
            { Id = id; Owner = side; Status = health; MaximumDurability = health.Hull + health.Shields; }

            public TCommand GetFacade<TCommand>() where TCommand : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TCommand healthFacade))
                {
                    return healthFacade;
                }

                TryGetFacade(out TCommand facade); return facade; }

            public bool TryGetFacade<TCommand>(out TCommand command)
                where TCommand : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out command))
                {
                    return true;
                }

                if (!IsUnit && typeof(TCommand) == typeof(IUnitTypeFacade) ||
                    !IsMine && typeof(TCommand) == typeof(IMiningFacilityFacade) ||
                    !IsBase && typeof(TCommand) == typeof(IPlayerBaseFacade) ||
                    !IsDefendPlatform && typeof(TCommand) == typeof(IStructureKindFacade) ||
                    !IsDefendPlatform && typeof(TCommand) == typeof(IDefendPlatformTypeFacade) ||
                    !IsSecondStation && typeof(TCommand) == typeof(ISecondStationFacade))
                { command = default; return false; }
                if (this is TCommand self) { command = self; return true; }
                if (RetreatCommand is TCommand retreat) { command = retreat; return true; }
                if (Status is IEntityTransformFacade { Transform: not null } transformFacade &&
                    transformFacade is TCommand typedTransform)
                { command = typedTransform; return true; }
                command = default;
                return false;
            }
        }

        private sealed class FakeHealthModel : IHealthModelObserver, IEntityTransformFacade
        {
            public event Action OnDestroy { add { } remove { } }

            public event Action OnValueChanged { add { } remove { } }

            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull { get; set; } = 1f;
            public ShipClass ShipClass { get; set; } = ShipClass.Capital;
            public bool HasLiveHardPoints => true;
            public float HullPercentage { get; set; } = 1f;
            public float Shields { get; set; } = 1f;
            public float ShieldPercentage { get; set; } = 1f;
            public bool IsDestroyed { get; set; }
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public PlayerId Owner => TestPlayers.Human;
            public Transform Transform { get; }
            public bool HasShields => true;

            public FakeHealthModel(Transform transform) { Transform = transform; }

            public IHardPointTarget[] GetShipUnits(HardPointType type) =>
                Array.Empty<IHardPointTarget>();
        }
    }
}
