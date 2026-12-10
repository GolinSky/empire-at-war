using System;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>A square map of <see cref="HalfSize"/> around the origin; no stations.</summary>
    internal sealed class TestMap : IMapModelObserver
    {
        /// <summary>Wide enough that no test position lies near its edge.</summary>
        public const float WIDE_HALF_SIZE = 100000f;

        public float HalfSize { get; }
        public Vector2Range SizeRange { get; }

        public TestMap(float halfSize = WIDE_HALF_SIZE)
        {
            HalfSize = halfSize;
            // The serialized package range exposes neither a value constructor nor writable bounds.
            SizeRange = JsonUtility.FromJson<Vector2Range>(FormattableString.Invariant(
                $"{{\"<Min>k__BackingField\":{{\"x\":{-halfSize},\"y\":{-halfSize}}},\"<Max>k__BackingField\":{{\"x\":{halfSize},\"y\":{halfSize}}}}}"));
        }

        public Vector3 GetStationPosition(PlayerId owner) =>
            throw new NotSupportedException("The test map places no stations.");
    }
}
