using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public interface IUnitSheetCatalog
    {
        UnitSheet Get(UnitTypeId unitType);
    }
}
