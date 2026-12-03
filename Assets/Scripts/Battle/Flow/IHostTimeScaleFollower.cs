namespace EmpireAtWar.Battle.Flow
{
    /// <summary>Online client: takes the host's time scale; the battle applies it only while it is being played.</summary>
    public interface IHostTimeScaleFollower
    {
        void FollowHost(float hostTimeScale);
    }
}
