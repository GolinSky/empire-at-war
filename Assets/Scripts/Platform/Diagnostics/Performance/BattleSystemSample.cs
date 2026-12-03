#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace EmpireAtWar.Platform.Diagnostics
{
    internal struct BattleSystemSample
    {
        public string Name;
        public long Nanoseconds;
        public long Bytes;
        public long Calls;
    }
}
#endif
