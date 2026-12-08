using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Navigation")]
    public sealed class ShipSpawnClearanceGridTests
    {
        private const ShipType SHIP_TYPE = ShipType.ISDI;
        private GameObject _hullObject;
        private GameObject _obstacleObject;
        private ShipSpawnClearance _clearance;
        private FixedFacing _facing;
        private float _height;
        private readonly PlayerId _owner = new PlayerId(0);

        [SetUp]
        public void SetUp()
        {
            _hullObject = new GameObject("Grid hull");
            BoxCollider hull = _hullObject.AddComponent<BoxCollider>();
            hull.center = new Vector3(3f, 0f, -2f);
            hull.size = new Vector3(4f, 2f, 8f);
            _hullObject.SetActive(false);
            ShipsData ships = AssetDatabase.LoadAssetAtPath<ShipsData>(
                "Assets/Settings/Data/Ship/Shared/ShipsData.asset");
            var assets = new TestAssets(hull);
            _height = assets.Load<ShipData>(ships.GetShipDataPath(SHIP_TYPE)).Height;
            _facing = new FixedFacing();
            _clearance = new ShipSpawnClearance(assets, _facing, ships);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_hullObject);
            if (_obstacleObject != null) Object.DestroyImmediate(_obstacleObject);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BlockObstructedCells_MatchesExactClearanceForOffsetRotatedHull(bool reservation)
        {
            if (reservation)
                _clearance.ReserveLanding(this, _owner, SHIP_TYPE, new Vector3(9f, 0f, 0f));
            else
            {
                _obstacleObject = new GameObject("Grid obstacle");
                BoxCollider obstacle = _obstacleObject.AddComponent<BoxCollider>();
                obstacle.size = new Vector3(4f, 2f, 6f);
                // Outside the map, but the hull at the edge can still intersect it.
                _obstacleObject.transform.position = new Vector3(12f, _height, 0f);
                Physics.SyncTransforms();
            }

            var grid = new SpawnAreaGridModel(20, -10f, -10f, 20f, 20f);
            grid.RevealAll();
            _facing.Queries = 0;
            _clearance.BlockObstructedCells(_owner, SHIP_TYPE, grid,
                new Bounds(Vector3.zero, new Vector3(20f, 0f, 20f)));
            Assert.That(_facing.Queries, Is.EqualTo(1));

            int blocked = 0;
            for (int row = 0; row < 20; row++)
                for (int column = 0; column < 20; column++)
                {
                    bool clear = _clearance.IsClear(_owner, SHIP_TYPE,
                        new Vector3(-9.5f + column, 0f, -9.5f + row));
                    Assert.That(grid.Get(column, row),
                        Is.EqualTo(clear ? SpawnAreaGridModel.OPEN : SpawnAreaGridModel.BLOCKED));
                    if (!clear) blocked++;
                }
            Assert.That(blocked, Is.GreaterThan(0));
        }

        [Test]
        public void BlockObstructedCells_ColliderAboveHullLeavesCellsOpen()
        {
            _obstacleObject = new GameObject("High obstacle");
            BoxCollider obstacle = _obstacleObject.AddComponent<BoxCollider>();
            obstacle.size = Vector3.one * 2f;
            _obstacleObject.transform.position = new Vector3(0f, _height + 20f, 0f);
            Physics.SyncTransforms();
            var grid = new SpawnAreaGridModel(20, -10f, -10f, 20f, 20f);
            grid.RevealAll();
            _clearance.BlockObstructedCells(_owner, SHIP_TYPE, grid,
                new Bounds(Vector3.zero, new Vector3(20f, 0f, 20f)));
            for (int row = 0; row < 20; row++)
                for (int column = 0; column < 20; column++)
                    Assert.That(grid.Get(column, row), Is.EqualTo(SpawnAreaGridModel.OPEN));
        }

        [Test]
        public void BlockObstructedCells_AfterLandingReleaseDoesNotRetainCandidatesOrBlockedCells()
        {
            var grid = new SpawnAreaGridModel(20, -10f, -10f, 20f, 20f);
            var map = new Bounds(Vector3.zero, new Vector3(20f, 0f, 20f));
            _clearance.ReserveLanding(this, _owner, SHIP_TYPE, Vector3.zero);
            grid.RevealAll();
            _clearance.BlockObstructedCells(_owner, SHIP_TYPE, grid, map);
            Assert.That(grid.GetAt(0.5f, 0.5f), Is.EqualTo(SpawnAreaGridModel.BLOCKED));

            _clearance.ReleaseLanding(this);
            grid.RevealAll();
            _facing.Queries = 0;
            _clearance.BlockObstructedCells(_owner, SHIP_TYPE, grid, map);

            Assert.That(_facing.Queries, Is.EqualTo(1));
            grid.BlockCandidates((x, z) => throw new InvalidOperationException("Stale landing candidate."));
            for (int row = 0; row < 20; row++)
                for (int column = 0; column < 20; column++)
                    Assert.That(grid.Get(column, row), Is.EqualTo(SpawnAreaGridModel.OPEN));
        }

        private sealed class TestAssets : IAssetService
        {
            private readonly BoxCollider _hull;
            public TestAssets(BoxCollider hull) => _hull = hull;
            public TSource Load<TSource>(string key) where TSource : Object =>
                AssetDatabase.LoadAssetAtPath<TSource>(AssetDatabase.GUIDToAssetPath(key));
            public TComponent LoadComponent<TComponent>(string key) where TComponent : Component =>
                (TComponent)(Component)_hull;
        }

        private sealed class FixedFacing : ISpawnFacing
        {
            public int Queries { get; set; }

            public Quaternion GetRotation(PlayerId owner)
            {
                Queries++;
                return Quaternion.Euler(0f, 90f, 0f);
            }

            public Quaternion GetLandingFacing(PlayerId owner, Vector3 position) => throw new System.NotSupportedException();

            public bool TryGetHostileCenter(PlayerId owner, Vector3 position, out Vector3 center) =>
                throw new System.NotSupportedException();
        }
    }
}
