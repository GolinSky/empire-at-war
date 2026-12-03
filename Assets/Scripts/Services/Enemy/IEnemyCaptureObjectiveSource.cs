using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    public interface IEnemyCaptureObjectiveSource
    {
        void AddStrategicObjectives(List<EnemyCaptureObjective> objectives, HostileIntelModel intel);
        void AddSquadronTargets(EnemySquadronCaptureAssignments assignments, HostileIntelModel intel);
    }
}
