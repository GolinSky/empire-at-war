using EmpireAtWar.Battle.Entities.Ships;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal readonly struct EnemyShipLanding
    {
        public bool Found { get; }
        public bool WaitsForBody { get; }
        public Vector3 Position { get; }
        public string Tier { get; }
        public string Anchor { get; }
        public bool Forced { get; }
        public bool Emergency { get; }
        public bool AnchorContested { get; }
        /// <summary>The heading the landing point was searched with; the ship lands with it.</summary>
        public ShipLandingFacing Facing { get; }

        public EnemyShipLanding(bool found, Vector3 position, string tier, string anchor, bool forced, bool emergency,
            ShipLandingFacing facing, bool anchorContested = false, bool waitsForBody = false)
        {
            Found = found;
            Position = position;
            Tier = tier;
            Anchor = anchor;
            Forced = forced;
            Emergency = emergency;
            Facing = facing;
            AnchorContested = anchorContested;
            WaitsForBody = waitsForBody;
        }

        public static EnemyShipLanding At(Vector3 position, string tier, string anchor, ShipLandingFacing facing) =>
            new EnemyShipLanding(true, position, tier, anchor, false, false, facing);

        public static EnemyShipLanding BodyWait() =>
            new EnemyShipLanding(false, default, "body", "none", false, false, ShipLandingFacing.Station,
                waitsForBody: true);
    }
}
