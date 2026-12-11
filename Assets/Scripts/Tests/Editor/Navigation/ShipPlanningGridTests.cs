using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, O2: ships whose reach meets no other on their layer skip the speed planner.
    [Category("Navigation")]
    public sealed class ShipPlanningGridTests
    {
        private static readonly ShipHullSpan _layer = new ShipHullSpan(-10f, 10f);
        private static readonly ShipHullSpan _otherLayer = new ShipHullSpan(50f, 70f);

        [Test]
        public void ReachesMeet_OnOneLayer_Neighbours()
        {
            var grid = new ShipPlanningGrid();
            int own = grid.Add(Vector2.zero, 600f, _layer);
            int other = grid.Add(new Vector2(1100f, 0f), 600f, _layer);

            Assert.That(grid.HasNeighbour(own), Is.True);
            Assert.That(grid.HasNeighbour(other), Is.True);
        }

        [Test]
        public void ReachesApart_OrOnAnotherLayer_Alone()
        {
            var grid = new ShipPlanningGrid();
            int own = grid.Add(Vector2.zero, 600f, _layer);
            grid.Add(new Vector2(1300f, 0f), 600f, _layer);
            grid.Add(new Vector2(100f, 0f), 600f, _otherLayer);

            Assert.That(grid.HasNeighbour(own), Is.False);
        }

        [Test]
        public void Clear_ForgetsEveryReach()
        {
            var grid = new ShipPlanningGrid();
            grid.Add(Vector2.zero, 600f, _layer);
            grid.Add(new Vector2(100f, 0f), 600f, _layer);

            grid.Clear();
            int own = grid.Add(Vector2.zero, 600f, _layer);

            Assert.That(grid.HasNeighbour(own), Is.False);
        }
    }
}
