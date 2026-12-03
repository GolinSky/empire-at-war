using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Models.Players;
using UnityEngine;
using Unity.Profiling;

namespace EmpireAtWar.Entities.Capture
{
    public sealed class CaptureStrengthSampler
    {
        private const float REFRESH_INTERVAL = 0.25f;
        private const int MAX_REFRESHES_PER_FRAME = 2;
        private const int MAX_VISITS_PER_FRAME = 4;
        private static readonly ProfilerMarker ShipsMarker = new ProfilerMarker("Battle.Capture.Strength.Ships");
        private static readonly ProfilerMarker SquadronsMarker = new ProfilerMarker("Battle.Capture.Strength.Squadrons");
        private static readonly ProfilerMarker BuildMarker = new ProfilerMarker("Battle.Capture.Strength.Build");
        private readonly IShipService _ships;
        private readonly ISquadronRegistry _squadrons;
        private readonly CaptureStrengthBuilder _builder;
        private readonly float _squadronWeight;
        private readonly IPlayerRoster _relations;
        private readonly List<float[]> _playerStrengths = new List<float[]>();
        private readonly Dictionary<TeamId, float> _hostileTeams = new Dictionary<TeamId, float>();
        private readonly List<(Func<Vector3, bool> Contains, Action Prepare)> _areas =
            new List<(Func<Vector3, bool> Contains, Action Prepare)>();
        private readonly List<CaptureStrength> _strengths = new List<CaptureStrength>();
        private readonly List<float> _nextRefresh = new List<float>();
        private float _time;
        private int _cursor;
        private bool _refreshAll;

        public CaptureStrength this[int index] => _strengths[index];

        public CaptureStrengthSampler(IShipService ships, ISquadronRegistry squadrons,
            IPlayerRoster relations, float squadronWeight)
        {
            _ships = ships;
            _squadrons = squadrons;
            _relations = relations;
            _builder = new CaptureStrengthBuilder(relations);
            _squadronWeight = squadronWeight;
        }

        public (float Friendly, float Hostile) GetTeamStrengths(int index, PlayerId owner)
        {
            float friendly = 0f;
            float hostile = 0f;
            _hostileTeams.Clear();
            foreach (PlayerSlot slot in _relations.Players)
            {
                float strength = _playerStrengths[index][slot.Id.Index];
                if (_relations.IsAllied(owner, slot.Id))
                    friendly += strength;
                else if (strength > 0f && _relations.IsHostile(owner, slot.Id))
                {
                    _hostileTeams.TryGetValue(slot.Team, out float teamStrength);
                    teamStrength += strength;
                    _hostileTeams[slot.Team] = teamStrength;
                    hostile = Mathf.Max(hostile, teamStrength);
                }
            }

            return (friendly, hostile);
        }

        public void Add(Func<Vector3, bool> contains, Action prepare = null)
        {
            _areas.Add((contains, prepare));
            _strengths.Add(default);
            _playerStrengths.Add(new float[MatchRules.MAX_PLAYERS]);
            _nextRefresh.Add(0f);
            _refreshAll = true;
        }

        public void Clear()
        {
            _areas.Clear();
            _strengths.Clear();
            _playerStrengths.Clear();
            _nextRefresh.Clear();
            _cursor = 0;
            _refreshAll = false;
        }

        public void Invalidate()
        {
            _refreshAll = true;
        }

        public void Tick(float deltaTime)
        {
            _time += deltaTime;
            bool refreshAll = _refreshAll;
            _refreshAll = false;
            int visits = refreshAll ? _areas.Count : Mathf.Min(_areas.Count, MAX_VISITS_PER_FRAME);
            int refreshLimit = refreshAll ? _areas.Count : MAX_REFRESHES_PER_FRAME;
            int refreshed = 0;
            for (int visit = 0; visit < visits && refreshed < refreshLimit; visit++)
            {
                if (_cursor >= _areas.Count) _cursor = 0;
                int index = _cursor++;
                if (!refreshAll && _time < _nextRefresh[index]) continue;
                _nextRefresh[index] = _time + REFRESH_INTERVAL;
                refreshed++;
                var area = _areas[index];
                if (area.Prepare != null) area.Prepare();
                _builder.Clear();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (ShipsMarker.Auto())
#endif
                _ships.AddShipStrength(area.Contains, _builder);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (SquadronsMarker.Auto())
#endif
                _squadrons.AddSquadronStrength(area.Contains, _squadronWeight, _builder);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (BuildMarker.Auto())
#endif
                _strengths[index] = _builder.Build();
                _builder.CopyPlayerStrengths(_playerStrengths[index]);
            }
        }
    }
}
