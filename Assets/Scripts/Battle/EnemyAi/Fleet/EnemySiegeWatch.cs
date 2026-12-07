using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal sealed class EnemySiegeWatch
    {
        public const float STALLED_SIEGE_SECONDS = 90f;
        public const float STALL_NO_FLIP_SECONDS = 120f;

        private readonly Dictionary<string, float> _belowAttackLineSince = new Dictionary<string, float>();
        private readonly Dictionary<string, (int OpenSites, bool Held, float Since)> _flipWatch =
            new Dictionary<string, (int, bool, float)>();
        private readonly List<string> _stale = new List<string>();

        public void ForgetZonesWithoutForce(Func<string, bool> hasForce)
        {
            _stale.Clear();
            foreach (string zoneId in _belowAttackLineSince.Keys)
            {
                if (!hasForce(zoneId))
                {
                    _stale.Add(zoneId);
                }
            }
            foreach (string zoneId in _stale)
            {
                _belowAttackLineSince.Remove(zoneId);
            }

            _stale.Clear();
            foreach (string zoneId in _flipWatch.Keys)
            {
                if (!hasForce(zoneId))
                {
                    _stale.Add(zoneId);
                }
            }
            foreach (string zoneId in _stale)
            {
                _flipWatch.Remove(zoneId);
            }
        }

        public void Forget(string zoneId)
        {
            _belowAttackLineSince.Remove(zoneId);
            _flipWatch.Remove(zoneId);
        }

        public bool IsStalledByResult(string zoneId, EnemyZoneObjective zone, float now)
        {
            if (EnemyZoneRules.IsCleared(zone) || zone.OpenSites == 0)
            {
                _flipWatch.Remove(zoneId);
                return false;
            }
            bool watched = _flipWatch.TryGetValue(zoneId, out var watch);
            bool progress = !watched || IsStallProgress(watch.OpenSites, watch.Held, zone.OpenSites, zone.IsHeld);
            _flipWatch[zoneId] = (zone.OpenSites, zone.IsHeld, progress ? now : watch.Since);
            return !progress && now - watch.Since >= STALL_NO_FLIP_SECONDS;
        }

        public bool IsBelowAttackLineTooLong(string zoneId, bool isGo, float now)
        {
            if (isGo)
            {
                _belowAttackLineSince.Remove(zoneId);
                return false;
            }
            if (!_belowAttackLineSince.TryGetValue(zoneId, out float since))
            {
                _belowAttackLineSince[zoneId] = now;
                return false;
            }
            if (now - since < STALLED_SIEGE_SECONDS)
            {
                return false;
            }

            _belowAttackLineSince.Remove(zoneId);
            return true;
        }

        internal static bool IsStallProgress(int previousOpenSites, bool previouslyHeld, int openSites, bool held) =>
            openSites < previousOpenSites || held && !previouslyHeld;
    }
}
