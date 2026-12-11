using System;
using UnityEngine;

namespace EmpireAtWar.Sandbox.ShipAvoidance
{
    /// <summary>The real ships the scenarios fly, one per role.</summary>
    [Serializable]
    public sealed class SandboxShipClasses
    {
        [SerializeField] private SandboxShipClass corvette;
        [SerializeField] private SandboxShipClass cruiser;
        [SerializeField] private SandboxShipClass heavyCruiser;
        [SerializeField] private SandboxShipClass capital;
        [SerializeField] private SandboxShipClass heroCapital;

        public SandboxShipClass Corvette => corvette;
        public SandboxShipClass Cruiser => cruiser;
        public SandboxShipClass HeavyCruiser => heavyCruiser;
        public SandboxShipClass Capital => capital;
        public SandboxShipClass HeroCapital => heroCapital;
    }
}
