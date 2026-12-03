using EmpireAtWar.Core;
using EmpireAtWar.Utils;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public sealed class SquadronFighterSpreadFacade : ISquadronFighterSpreadFacade
    {
        private readonly SquadronFlightModel _model;

        public SquadronFighterSpreadFacade(SquadronFlightModel model) => _model = model;

        public Vector3 FighterCentroid => _model.GetCentroid().ToUnity();

        public float LoiterRadius => _model.Data.LoiterRadius;
    }
}
