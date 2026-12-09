using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P4 (user 2026-12-09: the hero leads the fleet): the main force does not start an offensive state while its landed
    /// flagship is not with it, for at most <see cref="FLAGSHIP_WAIT_SECONDS"/> per absence (rule 8); after that the force
    /// goes and the flagship follows. The bound counts from the first held start and resets only when the flagship is
    /// with the group again or another flagship leads. <see cref="EnemyShipTaskGroup"/> folds it into its assembly gate.
    /// </summary>
    internal sealed class EnemyFlagshipWait
    {
        /// <summary>Longest the main force waits for its flagship before an offensive start.</summary>
        public const float FLAGSHIP_WAIT_SECONDS = 60f;
        /// <summary>The flagship is with the group when at least this share of the other ships is near it.</summary>
        public const float WITH_GROUP_SHARE = 0.5f;

        internal const string END_ARRIVED = "arrived";
        internal const string END_TIMEOUT = "timeout";
        internal const string END_RELEASED = "released";

        private IShipEntity _flagship;
        private float _startedAt = -1f;
        private bool _holding;
        private bool _timedOut;

        /// <summary>The last <see cref="Holds"/> started a wait: write the start row.</summary>
        internal bool Started { get; private set; }
        /// <summary>The last <see cref="Holds"/> ended a wait with this reason; null when it did not.</summary>
        internal string EndReason { get; private set; }
        /// <summary>Seconds since the wait started (for the rows).</summary>
        internal float WaitedSeconds { get; private set; }
        /// <summary>The flagship of the started or ended wait (for the rows).</summary>
        internal IShipEntity RowFlagship { get; private set; }

        /// <param name="startsOffense">The planned state is an offensive one the group is not in yet.</param>
        /// <param name="exempt">Station defense or a critical station: nothing waits for the flagship.</param>
        /// <param name="flagship">The landed flagship among <paramref name="ships"/>; null without one.</param>
        /// <returns>True while the offensive start must wait.</returns>
        internal bool Holds(bool startsOffense, bool exempt, IReadOnlyList<IShipEntity> ships, IShipEntity flagship,
            float now)
        {
            Started = false;
            EndReason = null;
            if (flagship != _flagship)
            {
                End(END_RELEASED, now);
                _flagship = flagship;
                _startedAt = -1f;
                _timedOut = false;
            }

            if (flagship == null)
            {
                return false;
            }

            if (IsWithGroup(ships, flagship))
            {
                End(END_ARRIVED, now);
                _startedAt = -1f;
                _timedOut = false;
                return false;
            }

            if (exempt || !startsOffense || _timedOut)
            {
                End(END_RELEASED, now);
                return false;
            }

            if (_startedAt < 0f)
            {
                _startedAt = now;
            }

            if (now - _startedAt >= FLAGSHIP_WAIT_SECONDS)
            {
                End(END_TIMEOUT, now);
                _timedOut = true;
                return false;
            }

            if (!_holding)
            {
                _holding = true;
                Started = true;
                RowFlagship = flagship;
            }

            WaitedSeconds = now - _startedAt;
            return true;
        }

        private void End(string reason, float now)
        {
            if (!_holding)
            {
                return;
            }

            _holding = false;
            EndReason = reason;
            RowFlagship = _flagship;
            WaitedSeconds = now - _startedAt;
        }

        /// <summary>
        /// At least <see cref="WITH_GROUP_SHARE"/> of the other ships are within <see cref="FleetCohesion.RADIUS"/> hull
        /// gap of the flagship; a flagship alone is with its group.
        /// </summary>
        internal static bool IsWithGroup(IReadOnlyList<IShipEntity> ships, IShipEntity flagship)
        {
            int others = 0;
            int near = 0;
            for (int i = 0; i < ships.Count; i++)
            {
                IShipEntity ship = ships[i];
                if (ship == flagship)
                {
                    continue;
                }

                others++;
                float gap = EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, flagship.WorldPosition) -
                    ship.NavigationRadius - flagship.NavigationRadius;
                if (gap <= FleetCohesion.RADIUS)
                {
                    near++;
                }
            }

            return others == 0 || near >= others * WITH_GROUP_SHARE;
        }
    }
}
