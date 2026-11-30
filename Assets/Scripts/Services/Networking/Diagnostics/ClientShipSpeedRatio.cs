using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Services.Networking.Diagnostics
{
    /// <summary>
    /// Online client: displayed ship speed ÷ host keyframe speed over one window. Displayed = horizontal distance the
    /// shown hull covered; host = mean keyframe speed at both window ends × window length. Only ships flying straight
    /// at a measurable speed count (a turn shortens the chord). Below 1 = the client shows the ship slower than the
    /// host simulates it.
    /// </summary>
    public sealed class ClientShipSpeedRatio
    {
        public const float MIN_HOST_SPEED = 5f;
        public const float MAX_TURN_RATE = 3f;

        private Dictionary<long, (Vector3 Position, EntityMotion Host)> _previous =
            new Dictionary<long, (Vector3, EntityMotion)>();
        private Dictionary<long, (Vector3 Position, EntityMotion Host)> _current =
            new Dictionary<long, (Vector3, EntityMotion)>();
        private double _sum;

        public int Count { get; private set; }
        public double Mean => Count > 0 ? _sum / Count : double.NaN;
        public double Min { get; private set; } = double.NaN;

        public void Begin()
        {
            _current.Clear();
            _sum = 0;
            Count = 0;
            Min = double.NaN;
        }

        public void Add(long entityId, Vector3 displayedPosition, EntityMotion host, float seconds)
        {
            _current[entityId] = (displayedPosition, host);
            if (!_previous.TryGetValue(entityId, out (Vector3 Position, EntityMotion Host) previous)) return;
            float hostSpeed = (previous.Host.Speed + host.Speed) * 0.5f;
            if (hostSpeed < MIN_HOST_SPEED || Mathf.Abs(previous.Host.TurnRate) > MAX_TURN_RATE ||
                Mathf.Abs(host.TurnRate) > MAX_TURN_RATE) return;
            Vector3 delta = displayedPosition - previous.Position;
            double ratio = new Vector2(delta.x, delta.z).magnitude / (hostSpeed * seconds);
            Count++;
            _sum += ratio;
            if (double.IsNaN(Min) || ratio < Min) Min = ratio;
        }

        /// <summary>This window's positions start the next window; ships not seen this window are dropped.</summary>
        public void End() => (_previous, _current) = (_current, _previous);
    }
}
