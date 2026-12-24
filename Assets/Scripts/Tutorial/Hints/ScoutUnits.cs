using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Platform.Assets;

namespace EmpireAtWar.Tutorial.Hints
{
    /// <summary>The scout the fog lesson asks for: a squadron or a fighter, bomber or interceptor ship.</summary>
    public sealed class ScoutUnits
    {
        private readonly IAssetService _assets;
        private readonly UnitCatalog _units;

        public ScoutUnits(IAssetService assets, UnitCatalog units)
        {
            _assets = assets;
            _units = units;
        }

        public bool IsScout(UnitRequest request)
        {
            if (request is SquadronUnitRequest) return true;
            if (!(request is ShipUnitRequest ship)) return false;
            ShipClass shipClass = _assets.Load<ShipData>(_units.GetShip(ship.Key).Data.AssetGUID).ShipClass;
            return shipClass == ShipClass.Fighter || shipClass == ShipClass.Bomber || shipClass == ShipClass.Interceptor;
        }
    }
}
