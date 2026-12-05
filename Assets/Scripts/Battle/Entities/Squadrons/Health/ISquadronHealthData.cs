using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface ISquadronHealthData
    {
        ShipClass ShipClass { get; }
        float MemberHull { get; }
        float MemberShields { get; }
        float LeaderHull { get; }
        float LeaderShields { get; }
        bool ProtectLeaderUntilEscortsLost { get; }
        float ShieldRegenFractionPerSecond { get; }
        float ShieldRegenerateDelay { get; }
        float LaserShieldDamageMultiplier { get; }
    }
}
