using global::VContainer;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// A game's own registrations on top of the shared ones. <see cref="ProjectScope"/> holds the game's asset; each
    /// scope calls its method after its own registrations, so order-0 callbacks of the game run last.
    /// </summary>
    public abstract class GameInstaller : ScriptableObject
    {
        /// <summary>False keeps this run off the analytics dashboards.</summary>
        public virtual bool SendsAnalytics => true;

        public virtual void InstallProject(IContainerBuilder builder)
        {
        }

        public virtual void InstallMainMenu(IContainerBuilder builder)
        {
        }

        public virtual void InstallBattle(IContainerBuilder builder)
        {
        }
    }
}
