using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    internal struct ShipAvoidanceInput
    {
        public int RegistrationId;
        public int Revision;
        public float2 Position;
        public float2 Forward;
        public float2 AimPoint;
        public float2 Destination;
        public float Speed;
        public float YawRate;
        public float RouteSpeed;
        public float Acceleration;
        public float RotationSpeed;
        public float TurnAcceleration;
        public float TravelLeft;
        public float Radius;
        public float Bottom;
        public float Top;
        public int LastSide;
        // False: hyperspace arrival or no state; every other ship ignores it (plan rule 4).
        public bool Valid;
        public bool Flying;
        public bool CanBend;
    }
}
