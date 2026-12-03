using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>One human's super weapons on the authority.</summary>
    public interface ISuperWeaponCommandHandler
    {
        void Fire(SuperWeaponType type, IEntity target);
    }
}
