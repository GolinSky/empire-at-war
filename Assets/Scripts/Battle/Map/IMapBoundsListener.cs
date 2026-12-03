using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Map
{
    public interface IMapBoundsListener
    {
        void OnBoundsChanged(Vector2Range bounds);
    }
}
