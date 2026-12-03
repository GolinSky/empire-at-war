using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Orders
{
    public readonly struct DestroyShipCommand
    {
        public PlayerId Issuer { get; }
        public long TargetId { get; }

        public DestroyShipCommand(PlayerId issuer, long targetId)
        {
            Issuer = issuer;
            TargetId = targetId;
        }
    }
}
