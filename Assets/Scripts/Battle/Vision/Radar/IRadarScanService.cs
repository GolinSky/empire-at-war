
namespace EmpireAtWar.Battle.Vision
{
    public interface IRadarScanService
    {
        void Register(IRadarScanner scanner);

        void Unregister(IRadarScanner scanner);
    }
}
