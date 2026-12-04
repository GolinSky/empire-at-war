using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Platform.Audio
{
    /// <summary>The local faction's announcer gate: clips, one cooldown per clip, the end-of-battle stop and the defeat line.</summary>
    public sealed class FactionAnnouncer : IFactionAnnouncer, IInitializable, ILateDisposable, IObserver<BattleResult>
    {
        private const float EVENT_COOLDOWN = AnnouncementCooldowns.EVENT;
        private readonly IInterfaceSfxService _audio;
        private readonly InterfaceSfxData _data;
        private readonly ProductionModel _model;
        private readonly INotifier<BattleResult> _results;
        private readonly Dictionary<AudioClip, float> _readyAt = new();
        private FactionAnnouncerSet _clips;
        private bool _ended;

        public FactionAnnouncerSet Clips => _clips;
        public bool IsEnded => _ended;

        public FactionAnnouncer(IInterfaceSfxService audio, InterfaceSfxData data, ProductionModel model,
            INotifier<BattleResult> results)
        {
            _audio = audio;
            _data = data;
            _model = model;
            _results = results;
        }

        public void Initialize()
        {
            _clips = _data.GetAnnouncer(_model.FactionType);
            _results.AddObserver(this);
        }

        public bool Announce(AudioClip clip, AnnouncementPriority priority, float cooldown = EVENT_COOLDOWN)
        {
            if (_ended || _readyAt.TryGetValue(clip, out float ready) && Time.unscaledTime < ready) return false;
            if (!_audio.TryPlayAnnouncement(clip, priority)) return false;
            _readyAt[clip] = Time.unscaledTime + cooldown;
            return true;
        }

        /// <summary>Plays the station-upgrade line, followed by <paramref name="unlocked"/> when it is not null.</summary>
        public void AnnounceStationUpgrade(AudioClip unlocked)
        {
            if (_ended || _readyAt.TryGetValue(_clips.StationUpgraded, out float ready) && Time.unscaledTime < ready) return;
            if (_audio.TryPlayStationUpgrade(_clips.StationUpgraded, unlocked))
                _readyAt[_clips.StationUpgraded] = Time.unscaledTime + EVENT_COOLDOWN;
        }

        public void UpdateState(BattleResult result)
        {
            if (_ended || result.Mode == GameMode.BattleSimulation) return;
            if (result.Outcome == BattleOutcome.EnemyVictory)
                _audio.TryPlayAnnouncement(_clips.Defeated, AnnouncementPriority.Defeat);
            _ended = true;
        }

        public void LateDispose()
        {
            _ended = true;
            _results.RemoveObserver(this);
        }
    }
}
