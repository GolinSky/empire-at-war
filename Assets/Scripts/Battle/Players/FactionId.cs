using System;

namespace EmpireAtWar.Battle.Players
{
    /// <summary>
    /// Identifies one faction by its stable id. The default value is <see cref="None"/>.
    /// Saves, messages and assets store the plain <see cref="Value"/>, never this struct.
    /// </summary>
    public readonly struct FactionId : IEquatable<FactionId>
    {
        // Stored as id + 1 so that default(FactionId) is None instead of the faction with id 0.
        private readonly int _encodedId;

        public static FactionId None => default;

        public bool IsNone => _encodedId == 0;

        /// <summary>Stable id of the faction; only valid when the id is not <see cref="None"/>.</summary>
        public int Value
        {
            get
            {
                if (IsNone)
                {
                    throw new InvalidOperationException("FactionId.None has no value.");
                }

                return _encodedId - 1;
            }
        }

        private FactionId(int id)
        {
            _encodedId = id + 1;
        }

        /// <summary>Negative ids are rejected: save fields that hold a faction use -1 for "no ally".</summary>
        public static FactionId FromInt(int id)
        {
            if (id < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(id), id, "Faction id must not be negative.");
            }

            return new FactionId(id);
        }

        public bool Equals(FactionId other) => _encodedId == other._encodedId;

        public override bool Equals(object obj) => obj is FactionId other && Equals(other);

        public override int GetHashCode() => _encodedId;

        public override string ToString() => IsNone ? "None" : $"Faction:{Value}";

        public static bool operator ==(FactionId left, FactionId right) => left.Equals(right);

        public static bool operator !=(FactionId left, FactionId right) => !left.Equals(right);
    }
}
