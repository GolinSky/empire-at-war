using EmpireAtWar.Models.SkirmishCamera;

namespace EmpireAtWar.Battle.Map
{
    public interface IMapBoundsListener
    {
        void OnBoundsChanged(Vector2Range bounds);
    }
}
