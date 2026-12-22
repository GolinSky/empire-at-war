using System;
using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyPendingBuild
    {
        public UnitRequest Request { get; }
        public float TimeLeft { get; private set; }
        internal float DeploymentWait { get; private set; }
        internal float DeploymentRetryIn { get; set; }
        internal bool IsReadyForDeployment => TimeLeft == 0f && DeploymentRetryIn == 0f;
        /// <summary>Released for deployment but over the tick's spawn budget: lands on the next tick without waiting again.</summary>
        internal bool IsReleased { get; set; }

        public EnemyPendingBuild(UnitRequest request, float timeLeft)
        {
            Request = request;
            TimeLeft = timeLeft;
        }

        internal void Advance(float deltaTime) => TimeLeft = Math.Max(0f, TimeLeft - deltaTime);

        internal void WaitForDeployment(float deltaTime) => DeploymentWait += deltaTime;
    }
}
