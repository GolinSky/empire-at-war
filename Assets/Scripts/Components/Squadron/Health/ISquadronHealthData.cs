using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Components.Squadrons.Health
{
    public interface ISquadronHealthData
    {
        ShipClass ShipClass { get; }
        float MemberHull { get; }
        float MemberShields { get; }
        float LeaderHull { get; }
        float LeaderShields { get; }
        bool ProtectLeaderUntilEscortsLost { get; }
        float ShieldRegenerateValue { get; }
        float ShieldRegenerateDelay { get; }
        float LaserShieldDamageMultiplier { get; }
    }
}
