using EmpireAtWar.Platform.Networking;
using Mirror;

namespace EmpireAtWar.Services.Networking.Messages
{
    /// <summary>
    /// Host → all, reliable: binds an entity id to its net index with its first keyframe.
    /// <see cref="Payload"/> is the unit's or structure's save JSON; clients spawn from it like a loaded save.
    /// </summary>
    public struct EntitySpawnMessage : NetworkMessage
    {
        public ushort Index;
        public long EntityId;
        public int OwnerIndex;
        public uint Tick;
        public double Time;
        public EntityKeyframe Keyframe;
        public EntitySpawnKind Kind;
        public string Payload;
        /// <summary>A ship still in its hyperspace jump; clients play the jump instead of placing it arrived.</summary>
        public bool IsArriving;
        /// <summary>Keyframes come every tick without rates (squadron roots); clients interpolate and skip correction stats.</summary>
        public bool IsInterpolated;
    }
}
