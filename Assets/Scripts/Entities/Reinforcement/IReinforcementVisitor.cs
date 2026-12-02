using EmpireAtWar.Components.Ui.Tooltip;
using System;
using System.Collections.Generic;
using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Models.Reinforcement;
using EmpireAtWar.Ui.Base;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Entities.Reinforcement
{
    public interface IReinforcementVisitor
    {
        void Handle(ISpawnShipUi spawnShipUi);

        void OnRelease(ISpawnShipUi spawnShipUi);
    }
}
