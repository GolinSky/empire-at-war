using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Entities.Tooltip
{
    public interface IUnitSheetCatalog
    {
        UnitSheet Get(UnitTypeId unitType);
    }
}
