using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// When a ship is where along its route (plan Ship_Speed_Planning_SIPP): pieces of constant acceleration over route
    /// distance. Times are seconds from the planning tick. Past the last piece the ship keeps its last speed, clamped at
    /// the route's end.
    /// </summary>
    public sealed class ShipSpeedProfile
    {
        private readonly List<Piece> _pieces = new List<Piece>();

        public ShipRoute Route { get; }
        public float StartDistance { get; }
        public float StartSpeed { get; }

        public ShipSpeedProfile(ShipRoute route, float startDistance, float startSpeed)
        {
            Route = route;
            StartDistance = startDistance;
            StartSpeed = startSpeed;
        }

        public int PieceCount => _pieces.Count;
        /// <summary>No safe plan was found: this profile only brakes the ship to a stop (rule 6).</summary>
        public bool IsHold { get; set; }
        public float EndTime => _pieces.Count == 0 ? 0f : _pieces[_pieces.Count - 1].EndTime;

        /// <summary>Appends a piece that starts where the previous one ended.</summary>
        public void Add(float duration, float acceleration)
        {
            Evaluate(EndTime, out float distance, out float speed);
            _pieces.Add(new Piece(EndTime, distance, speed, acceleration, duration));
        }

        /// <summary>Appends a wait at speed 0 until <paramref name="time"/> (no-op when already there).</summary>
        public void WaitUntil(float time)
        {
            if (time > EndTime) Add(time - EndTime, 0f);
        }

        public void Evaluate(float time, out float distance, out float speed)
        {
            if (_pieces.Count == 0 || time <= 0f)
            {
                distance = StartDistance;
                speed = StartSpeed;
            }
            else
            {
                Piece piece = _pieces[Find(time)];
                float local = Mathf.Min(time, piece.EndTime) - piece.StartTime;
                distance = piece.StartDistance + piece.StartSpeed * local + 0.5f * piece.Acceleration * local * local;
                speed = Mathf.Max(0f, piece.StartSpeed + piece.Acceleration * local);
                // Past the plan: the ship keeps its last speed.
                if (time > piece.EndTime) distance += speed * (time - piece.EndTime);
            }
            distance = Mathf.Min(distance, Route.Length);
        }

        /// <summary>The hull box at <paramref name="time"/>, heading along the route there.</summary>
        public ShipHullBox HullAt(float time, float halfLength, float halfWidth)
        {
            Evaluate(time, out float distance, out _);
            int piece = 0;
            Vector3 point = Route.EvaluateDistance(distance, ref piece, out Vector3 tangent, out _);
            var forward = new Vector2(tangent.x, tangent.z);
            forward = forward.sqrMagnitude > float.Epsilon ? forward.normalized : Vector2.up;
            return new ShipHullBox(new Vector2(point.x, point.z), forward, halfLength, halfWidth);
        }

        private int Find(float time)
        {
            for (int i = 0; i < _pieces.Count - 1; i++)
            {
                if (time < _pieces[i].EndTime) return i;
            }
            return _pieces.Count - 1;
        }

        private readonly struct Piece
        {
            public readonly float StartTime;
            public readonly float StartDistance;
            public readonly float StartSpeed;
            public readonly float Acceleration;
            public readonly float Duration;

            public Piece(float startTime, float startDistance, float startSpeed, float acceleration, float duration)
            {
                StartTime = startTime;
                StartDistance = startDistance;
                StartSpeed = startSpeed;
                Acceleration = acceleration;
                Duration = duration;
            }

            public float EndTime => StartTime + Duration;
        }
    }
}
