using System;
using UnityEngine;

namespace EmpireAtWar.Sandbox.ShipAvoidance
{
    /// <summary>Movement values of one real ship, copied from its ShipData asset when the scene was built.</summary>
    [Serializable]
    public sealed class SandboxShipClass
    {
        [SerializeField] private string displayName;
        [SerializeField] private float speed;
        [SerializeField] private float acceleration;
        [SerializeField] private float rotationSpeed;
        [SerializeField] private float turnAcceleration;
        [SerializeField] private float radius;
        [SerializeField] private float pivotHeight;
        [SerializeField] private float hullBottom;
        [SerializeField] private float hullTop;
        [Tooltip("Off = the ship holds its course and other ships go around it.")]
        [SerializeField] private bool yields;

        public string DisplayName => displayName;
        public float Speed => speed;
        public float Acceleration => acceleration;
        public float RotationSpeed => rotationSpeed;
        public float TurnAcceleration => turnAcceleration;
        public float Radius => radius;
        public float PivotHeight => pivotHeight;
        public float Baseline => pivotHeight + hullBottom;
        public float HullHeight => hullTop - hullBottom;
        public bool Yields => yields;

        /// <summary>Seconds this hull needs to turn a quarter circle from rest: its look-ahead for avoidance.</summary>
        public float QuarterTurnSeconds => 90f / rotationSpeed + rotationSpeed / turnAcceleration;
    }
}
