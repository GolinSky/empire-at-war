using System;
using System.Collections.Generic;

namespace EmpireAtWar.Entities.BaseEntity.Orders
{
    /// <summary>
    /// Shared by every unit of one attack-move order. Pools what the group detects into one
    /// engagement set and counts attackers per enemy so the group spreads across the enemy formation
    /// instead of focusing a single target.
    /// </summary>
    /// <remarks>
    /// Both counts are kept as members report and claim: every member queries the set every tick, and scanning
    /// each member's contacts and claims made a 250-ship attack-move cost tens of ms per frame (seconds when the
    /// whole group re-selected at once).
    /// </remarks>
    public sealed class AttackMoveEngagement
    {
        private readonly Dictionary<int, List<IEntity>> _contacts = new Dictionary<int, List<IEntity>>();
        private readonly Dictionary<int, IEntity> _claims = new Dictionary<int, IEntity>();
        // Enemy → how many members currently report it; the keys are the engagement set.
        private readonly Dictionary<IEntity, int> _reporters = new Dictionary<IEntity, int>();
        // Enemy → how many members claim it.
        private readonly Dictionary<IEntity, int> _attackers = new Dictionary<IEntity, int>();
        // Member → its slot, its flight height and how far short of its slot it stopped (slot minus stop position).
        // Ships in other height layers pass over or under each other, so a stop pulls back only its own layer
        // (a deep-flying dreadnought stops at its long range without holding the group back).
        public const float SAME_LAYER_HEIGHT = 50f;
        private readonly Dictionary<int, PullBack> _pullBacks = new Dictionary<int, PullBack>();

        private int _nextMemberId;
        private string _groupId;

        /// <summary>A transit group falls back to a normal attack-move once blocked this long (G6.4).</summary>
        public const float TRANSIT_BLOCK_SECONDS = 20f;
        /// <summary>A block gap longer than this starts a new block.</summary>
        public const float TRANSIT_BLOCK_GAP_SECONDS = 5f;
        /// <summary>This many non-strikecraft enemies in reach ahead block the route.</summary>
        public const int TRANSIT_BLOCKING_SHIPS = 3;
        private readonly bool _transit;
        private float _blockedSince = float.NaN;
        private float _lastBlockedAt = float.NegativeInfinity;

        // Only engagements included in a save need a serialized identity.
        public string GroupId => _groupId ??= Guid.NewGuid().ToString("N");

        public AttackMoveEngagement(string groupId = null, bool transit = false)
        {
            _groupId = groupId;
            _transit = transit;
        }

        /// <summary>
        /// G6: members fly on past contacts and fire in passing. Once a member has been blocked for
        /// <see cref="TRANSIT_BLOCK_SECONDS"/> the whole group fights as a normal attack-move.
        /// </summary>
        public bool IsTransit(float now) => _transit && !_transitEnded &&
            (float.IsNaN(_blockedSince) || now - _blockedSince < TRANSIT_BLOCK_SECONDS);

        private bool _transitEnded;

        /// <summary>
        /// N2 (2026-11-30 battle): a member was shot by an enemy in its reach. The whole group stops passing through and
        /// fights that force as a normal attack-move; it does not fly on taking fire.
        /// </summary>
        public void EndTransit() => _transitEnded = true;

        /// <summary>A member is stopped by a blocking force at <paramref name="now"/>.</summary>
        public void ReportTransitBlocked(float now)
        {
            if (float.IsNaN(_blockedSince) || now - _lastBlockedAt > TRANSIT_BLOCK_GAP_SECONDS) _blockedSince = now;
            _lastBlockedAt = now;
        }

        /// <summary>Enemies in reach ahead block a transit: enough of them, or one capital-size hull or larger.</summary>
        public static bool TransitBlocks(int enemiesAheadInReach, bool capitalAhead) =>
            capitalAhead || enemiesAheadInReach >= TRANSIT_BLOCKING_SHIPS;

        public int Join()
        {
            int member = _nextMemberId++;
            _contacts.Add(member, new List<IEntity>());
            return member;
        }

        public void Leave(int member)
        {
            ClearContacts(_contacts[member]);
            _contacts.Remove(member);
            DropClaim(member);
            _pullBacks.Remove(member);
        }

        /// <summary>
        /// The member stopped short of its slot (an enemy came into its reach). Members whose slots lie behind
        /// this one along the shortfall shift their slots back by it, so rear rows do not fly into the stopped line.
        /// </summary>
        public void SetPullBack(int member, float slotX, float slotZ, float height, float pullX, float pullZ) =>
            _pullBacks[member] = new PullBack(slotX, slotZ, height, pullX, pullZ);

        public void ClearPullBack(int member) => _pullBacks.Remove(member);

        /// <summary>
        /// The largest shortfall of another member in this height layer whose slot is ahead of this slot along that
        /// shortfall; false when no such member stopped short.
        /// </summary>
        public bool TryGetPullBack(int member, float slotX, float slotZ, float height, out float pullX,
            out float pullZ)
        {
            pullX = 0f;
            pullZ = 0f;
            float best = 0f;
            foreach (KeyValuePair<int, PullBack> entry in _pullBacks)
            {
                if (entry.Key == member) continue;
                PullBack pull = entry.Value;
                if (Math.Abs(pull.Height - height) > SAME_LAYER_HEIGHT) continue;
                float length = (float)Math.Sqrt(pull.PullX * pull.PullX + pull.PullZ * pull.PullZ);
                if (length <= best) continue;
                // Ahead: the stopped member's slot is farther along its shortfall than this slot.
                float ahead = ((pull.SlotX - slotX) * pull.PullX + (pull.SlotZ - slotZ) * pull.PullZ) / length;
                if (ahead <= 0f) continue;
                best = length;
                pullX = pull.PullX;
                pullZ = pull.PullZ;
            }

            return best > 0f;
        }

        /// <summary>
        /// Where a member heads after a pull-back: its slot moved back along its own approach line (position → slot)
        /// by the part of the shortfall that points along that line, never behind the member. A shortfall across the
        /// approach, or one longer than the distance left, would otherwise turn the ship around (battle 2026-11-30:
        /// goals jumped up to 3,800 behind flying ships).
        /// </summary>
        public static void GetPulledGoal(float positionX, float positionZ, float slotX, float slotZ, float pullX,
            float pullZ, out float goalX, out float goalZ)
        {
            goalX = slotX;
            goalZ = slotZ;
            float toSlotX = slotX - positionX;
            float toSlotZ = slotZ - positionZ;
            float distance = (float)Math.Sqrt(toSlotX * toSlotX + toSlotZ * toSlotZ);
            if (distance <= float.Epsilon) return;
            float along = (pullX * toSlotX + pullZ * toSlotZ) / distance;
            if (along <= 0f) return;
            float back = Math.Min(along, distance) / distance;
            goalX = slotX - toSlotX * back;
            goalZ = slotZ - toSlotZ * back;
        }

        // IList, not IEnumerable: the radar's ObservableList boxes its enumerator.
        public void Report(int member, IList<IEntity> detected)
        {
            List<IEntity> contacts = _contacts[member];
            ClearContacts(contacts);
            for (int i = 0; i < detected.Count; i++)
            {
                IEntity enemy = detected[i];
                if (!IsAlive(enemy)) continue;
                contacts.Add(enemy);
                Increment(_reporters, enemy);
            }
        }

        public bool Contains(IEntity enemy) => IsAlive(enemy) && _reporters.ContainsKey(enemy);

        public bool HasPreferred(Func<IEntity, bool> isPreferred)
        {
            foreach (IEntity enemy in _reporters.Keys)
                if (IsAlive(enemy) && isPreferred(enemy)) return true;
            return false;
        }

        // Ship facing rank steps; ship threat ranks are 0–2 (ShipEngagement.ThreatRank).
        private const int SHIP_PREFERRED_RANK = 3;
        private const int SHIP_AHEAD_RANK = 6;
        private const int SHIP_IN_REACH_RANK = 12;

        /// <summary>
        /// Facing priority of a ship on attack-move, used with no preferred filter: in weapon reach first, then not
        /// behind the hull (<paramref name="ahead"/>), then the loadout's preferred class, then
        /// <paramref name="threatRank"/> (0–2). A far preferred enemy no longer turns a ship away from one in reach
        /// (battle 2026-11-30: 584 facing switches to an enemy out of reach); an enemy behind is faced only when none
        /// in reach is ahead (battle 2026-12-01: a Victory II turned 162° to a frigate behind it).
        /// </summary>
        public static int ShipFacingRank(bool inReach, bool ahead, bool preferred, int threatRank) =>
            (inReach ? SHIP_IN_REACH_RANK : 0) + (ahead ? SHIP_AHEAD_RANK : 0) + (preferred ? SHIP_PREFERRED_RANK : 0) +
            threatRank;

        /// <summary>
        /// The member keeps facing <paramref name="current"/> while it is alive and still reported by the group, and
        /// either it is in held reach or no enemy is (<paramref name="hasEnemyInHeldReach"/>); otherwise it searches
        /// again. An in-reach target is kept until it leaves reach (battle 2026-11-30: 1,310 facing switches, 123
        /// within 1 s); an out-of-reach one until an enemy comes into reach (18:56 battle: 729 out-of-reach switches,
        /// 349 within 3 s, the bow hunting between them).
        /// </summary>
        public bool KeepsFacing(IEntity current, Func<IEntity, bool> isInHeldReach, Func<bool> hasEnemyInHeldReach) =>
            current != null && Contains(current) && (isInHeldReach(current) || !hasEnemyInHeldReach());

        /// <summary>
        /// Claims a live enemy: preferred enemies first, then the highest <paramref name="priority"/> (for ships:
        /// in weapon reach, then threat), then the fewest other attackers, nearest first on ties.
        /// Only enemies passing <paramref name="isEligible"/> (all when null) count; a null priority ranks all
        /// equal. Returns null and drops the member's claim when none qualifies.
        /// </summary>
        public IEntity SelectTarget(int member, Func<IEntity, float> distance, Func<IEntity, bool> isPreferred,
            Func<IEntity, bool> isEligible = null, Func<IEntity, int> priority = null)
        {
            DropClaim(member);
            IEntity best = null;
            bool bestPreferred = false;
            int bestPriority = int.MinValue;
            int fewestAttackers = int.MaxValue;
            float nearest = float.PositiveInfinity;
            foreach (IEntity enemy in _reporters.Keys)
            {
                if (!IsAlive(enemy) || (isEligible != null && !isEligible(enemy))) continue;
                bool preferred = isPreferred(enemy);
                if (bestPreferred && !preferred) continue;
                bool outranks = preferred && !bestPreferred;
                int rank = priority == null ? 0 : priority(enemy);
                if (!outranks && rank < bestPriority) continue;
                outranks |= rank > bestPriority;
                _attackers.TryGetValue(enemy, out int attackers);
                if (!outranks && attackers > fewestAttackers) continue;
                float range = distance(enemy);
                if (!outranks && attackers == fewestAttackers && range >= nearest) continue;
                best = enemy;
                bestPreferred = preferred;
                bestPriority = rank;
                fewestAttackers = attackers;
                nearest = range;
            }

            if (best != null)
            {
                _claims[member] = best;
                Increment(_attackers, best);
            }

            return best;
        }

        private void ClearContacts(List<IEntity> contacts)
        {
            for (int i = 0; i < contacts.Count; i++) Decrement(_reporters, contacts[i]);
            contacts.Clear();
        }

        private void DropClaim(int member)
        {
            if (!_claims.TryGetValue(member, out IEntity claimed)) return;
            _claims.Remove(member);
            Decrement(_attackers, claimed);
        }

        private static void Increment(Dictionary<IEntity, int> counts, IEntity enemy)
        {
            counts.TryGetValue(enemy, out int count);
            counts[enemy] = count + 1;
        }

        private static void Decrement(Dictionary<IEntity, int> counts, IEntity enemy)
        {
            int count = counts[enemy] - 1;
            if (count == 0) counts.Remove(enemy);
            else counts[enemy] = count;
        }

        private static bool IsAlive(IEntity enemy) =>
            !enemy.HealthModel.IsDestroyed && enemy.HealthModel.HasUnits && !enemy.IsCloaked();

        private readonly struct PullBack
        {
            public readonly float SlotX;
            public readonly float SlotZ;
            public readonly float Height;
            public readonly float PullX;
            public readonly float PullZ;

            public PullBack(float slotX, float slotZ, float height, float pullX, float pullZ)
            {
                SlotX = slotX;
                SlotZ = slotZ;
                Height = height;
                PullX = pullX;
                PullZ = pullZ;
            }
        }
    }
}
