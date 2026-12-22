using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Health
{
    public interface IHealthModelObserver : IModelObserver, IEntityStatus
    {
        event Action OnValueChanged;

        IReadOnlyList<IReadOnlyHardPointModel> HardPointModels { get; }
        float Hull { get; }
        float HullPercentage { get; }
        float Shields { get; }
        float ShieldPercentage { get; }
        bool IsLostShieldGenerator { get; }
        bool HasLiveHardPoints { get; }
        bool HasShields { get; }
        /// <summary>Stations: hull and hardpoints take full damage, without the matrix's structure damage scale.</summary>
        bool TakesFullStructureDamage => false;
        PlayerId Owner { get; }

        IHardPointTarget[] GetShipUnits(HardPointType hardPointType);

        /// <summary>Replaces the buffer with the units targeted by <see cref="HardPointType.Any"/>.</summary>
        void CopyShipUnits(List<IHardPointTarget> destination)
        {
            destination.Clear();
            IHardPointTarget[] units = GetShipUnits(HardPointType.Any);
            for (int i = 0; i < units.Length; i++) destination.Add(units[i]);
        }
    }
}
