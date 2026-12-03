using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface ISquadronHealthComponent : IHealthComponent
    {
        /// <summary>Restores every fighter to full health for a reused squadron.</summary>
        void Respawn();
    }
}
