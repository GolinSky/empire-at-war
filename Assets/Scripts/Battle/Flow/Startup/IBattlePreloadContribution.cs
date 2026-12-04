using EmpireAtWar.Platform.Assets;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// Assets another layer needs before Running; begun in the first (shared) preload batch. The layer names its own
    /// types (Battle may not name Ui types), so no key is a bare string here.
    /// </summary>
    public interface IBattlePreloadContribution
    {
        void BeginShared(CachedAssetService assets, GameMode mode);
    }
}
