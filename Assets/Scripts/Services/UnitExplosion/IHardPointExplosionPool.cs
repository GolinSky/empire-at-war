using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using UnityEngine;

namespace EmpireAtWar.Services.UnitExplosion
{
    public interface IHardPointExplosionPool
    {
        /// <summary>
        /// Plays one hardpoint destruction explosion at the supplied world scale, following its VFX anchor.
        /// A null fog visibility means the unit is never hidden by the local fog of war. The hardpoint type picks
        /// the lasting burn: its size and any type-specific emitters.
        /// </summary>
        void Play(Transform anchor, IFogVisibilityFacade fogVisibility, float scale, HardPointType type);

        void Stop(Transform anchor);
    }
}
