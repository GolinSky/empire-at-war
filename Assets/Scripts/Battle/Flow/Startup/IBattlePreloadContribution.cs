using EmpireAtWar.Platform.Assets;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>Assets another layer needs before Running; begun in the first (shared) preload batch.</summary>
    public interface IBattlePreloadContribution
    {
        void BeginShared(CachedAssetService assets);
    }
}
