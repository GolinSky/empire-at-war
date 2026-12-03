using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Platform.Saves;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface IHangarSaveFacade : IEntityFacade
    {
        HangarSave Capture();

        /// <param name="squadrons">Restored squadrons by saved id; launched ones missing from it are not taken back.</param>
        void Restore(HangarSave save, IReadOnlyDictionary<long, Squadron> squadrons);
    }
}
