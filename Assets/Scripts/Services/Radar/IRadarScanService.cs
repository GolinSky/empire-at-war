
namespace EmpireAtWar.Services.Radar
{
    public interface IRadarScanService
    {
        void Register(IRadarScanner scanner);

        void Unregister(IRadarScanner scanner);
    }
}
