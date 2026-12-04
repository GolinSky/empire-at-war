using System;
using System.Collections.Generic;
using EmpireAtWar.Ui.Base;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public interface IReinforcementVisitor
    {
        void Handle(SpawnShipView spawnShipUi);

        void OnRelease(SpawnShipView spawnShipUi);
    }
}
