using System;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    public interface IEconomyModelObserver : IModelObserver
    {
        event Action<float> OnMoneyChanged;

        float Money { get; }
    }
}
