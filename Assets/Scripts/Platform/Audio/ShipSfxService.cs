using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Camera;
using UnityEngine;
using UnityEngine.Audio;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Platform.Audio
{
    [LifecycleOrder(Tick = LifecycleOrders.SHIP_SFX_TICK,
        LateTick = LifecycleOrders.SHIP_SFX_LATE_TICK, Dispose = LifecycleOrders.SHIP_SFX_DISPOSE)]
    public sealed class ShipSfxService : IShipSfxService, IWorldSfxService, ITickable, ILateTickable, IOrderedDisposable
    {
        private const string SFX_DUCK_VOLUME_PARAMETER = "SfxDuckVolume";
        private const float MIN_AUDIBLE_GAIN = 0.01f;
        private const float FADE_TIME = 0.04f;
        private const float LOOP_LEASE = 0.12f;
        private const float MAX_WEAPON_LOOP_INTERVAL = 0.2f;
        private const float MAX_MIX_VOLUME = 1f;
        private const float MIX_SMOOTH_TIME = 0.05f;
        // All weapon voices together stay near -6 dB so cues and impacts sit above the gunfire.
        private const float WEAPON_MIX_VOLUME = 0.5f;
        // Camera-driven gain changes fade over this time instead of jumping per frame.
        private const float GAIN_FADE_TIME = 0.1f;
        // Non-weapon cues at or above this priority (deaths, abilities, hyperspace) skip the burst throttle.
        private const float UNTHROTTLED_PRIORITY = 60f;

        private readonly IAudioService _audioService;
        private readonly ICameraService _cameraService;
        private readonly IVisionService _visionService;
        private readonly IEntityLocator _entities;
        private readonly ILocalPlayer _localPlayer;
        private readonly IInterfaceSfxService _interfaceSfx;
        private readonly IMusicService _music;

        private readonly ShipSfxSources _sources;
        private readonly ShipSfxData _data;
        private readonly CameraData _cameraData;
        private readonly AudioMixer _mixer;
        private readonly VoiceSlot[] _slots;
        private readonly BattleClock _clock;
        // Per-sound and voice cooldowns run on battle time: frozen while paused, faster at a higher game speed.
        private readonly Dictionary<SfxProfile, float> _cooldowns = new Dictionary<SfxProfile, float>();
        private readonly Queue<float> _starts = new Queue<float>();

        private float _time;
        private float _voiceReadyAt;
        private float _mix;
        private float _engineMix;
        private float _weaponMix;
        private float _mixAppliedAt;
        private AudioClip _lastAlarm;

        private int _timeFrame = -1;

        private bool _disposed;
        private bool _mixDirty = true;
        private bool _hasDuckState;
        private bool _hasMix;
        private bool _voiceDucking;

        public ShipSfxService(IAudioService audioService, ICameraService cameraService, IVisionService visionService,
            ILocalPlayer localPlayer, ShipSfxSources sources, ShipSfxData data, CameraData cameraData,
            IInterfaceSfxService interfaceSfx, IMusicService music, IEntityLocator entities, BattleClock clock)
        {
            _clock = clock;
            _sources = sources;
            _data = data;
            _audioService = audioService;
            _cameraService = cameraService;
            _cameraData = cameraData;
            _visionService = visionService;
            _entities = entities;
            _localPlayer = localPlayer;
            _interfaceSfx = interfaceSfx;
            _music = music;
            _mixer = sources.Voice.outputAudioMixerGroup.audioMixer;
            _slots = new VoiceSlot[data.PoolVoices];
            sources.Voice.ignoreListenerPause = true;
            sources.Voice.priority = 32;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = 0; i < _slots.Length; i++) Stop(i);
            _audioService.Stop(_sources.Voice);
            _mixer.SetFloat(SFX_DUCK_VOLUME_PARAMETER,0f);
            _music.SetVoiceDucking(false);
            _audioService.SetGamePaused(false);
        }

        public bool TryPlayOneShot(ShipSfxHandle ship, SfxProfile sfx, Vector3 position) =>
            Request(ship.Owner, ship, sfx, position, null, false, 1f, 1f, 0f);

        public bool TryPlayOneShot(PlayerId owner, SfxProfile sound, Vector3 position) =>
            Request(owner, null, sound, position, null, false, 1f, 1f, 0f);

        public void StopOneShots(SfxProfile sound)
        {
            if (_disposed) return;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Owner != null || _slots[i].Sound != sound) continue;
                Stop(i);
                _mixDirty = true;
            }
        }

        public bool TryPlayShieldImpact(ShipSfxHandle ship, Vector3 position) =>
            Request(ship.Owner, ship, _data.ShieldImpact, position, null, false, 1f, 1f, 0f, isImpact: true);

        public bool TryHoldLoop(ShipSfxHandle ship, SfxProfile loop, Vector3 position, float volumeScale, float pitch) =>
            Request(ship.Owner, ship, loop, position, null, true, volumeScale, pitch, LOOP_LEASE);

        public bool TryHoldEngine(ShipSfxHandle ship, SfxProfile loop, Vector3 position, float volumeScale, float pitch) =>
            Request(ship.Owner, ship, loop, position, null, true, volumeScale, pitch, LOOP_LEASE, true);

        public bool TryPlayWeaponShot(ShipSfxHandle ship, WeaponProfile weapon, Transform muzzle, float shotInterval)
        {
            if (_disposed || Time.timeScale == 0f || muzzle == null) return false;
            SfxProfile sound = _data.GetWeapon(weapon.WeaponType, weapon.Family);
            float interval = shotInterval / Time.timeScale;
            bool loop = sound.Loop && weapon.ShotsPerSalvo > 1 && interval <= MAX_WEAPON_LOOP_INTERVAL;
            float pitch = UnityEngine.Random.Range(0.96f, 1.04f);
            return Request(ship.Owner, ship, sound, muzzle.position, muzzle, loop, 1f, pitch,
                Mathf.Max(0.08f, interval) + FADE_TIME * 2f, isWeapon: true);
        }

        private bool Request(PlayerId owner, ShipSfxHandle ship, SfxProfile sound, Vector3 position, Transform emitter,
            bool loop, float scale, float pitch, float lease, bool isEngine = false, bool destruction = false,
            bool isWeapon = false, bool isImpact = false)
        {
            if (_disposed || ship != null && ship.IsDestroyed && !destruction) return false;
            if (sound.LocalFeedback && !_localPlayer.IsLocal(owner)) return false;
            UpdateTime();
            float pan = 0f;
            float gain = sound.LocalFeedback ? 1f : GetGain(owner, ship, position, isEngine, out pan);
            for (int i = 0; loop && i < _slots.Length; i++)
            {
                if (_slots[i].Owner != ship || _slots[i].Sound != sound || !_slots[i].Loop) continue;
                _slots[i].Position = position;
                _slots[i].Emitter = emitter;
                _slots[i].Gain = gain;
                _slots[i].Pan = pan;
                _slots[i].VolumeScale = scale;
                // An inaudible loop is not extended: its lease runs out and it fades instead of cutting.
                if (gain * scale < MIN_AUDIBLE_GAIN) return false;
                _slots[i].EndsAt = _time + lease;
                _sources.Sfx[i].pitch = pitch;
                _mixDirty = true;
                return true;
            }
            if (Time.timeScale == 0f || gain * scale < MIN_AUDIBLE_GAIN) return false;
            if (_cooldowns.TryGetValue(sound, out float readyAt) && _clock.Elapsed < readyAt) return false;
            while (_starts.Count > 0 && _time - _starts.Peek() >= _data.StartWindow) _starts.Dequeue();
            bool throttleStart = ship != null && !sound.LocalFeedback && !isImpact &&
                (isWeapon || sound.Priority < UNTHROTTLED_PRIORITY);
            if (throttleStart && _starts.Count >= _data.StartsPerWindow) return false;
            // An impact belongs to the hit ship's hull, not to its guns, so it skips the per-ship voice cap.
            int slot = FindSlot(isImpact ? null : ship, sound, gain, isEngine);
            if (slot < 0) return false;
            AudioClip clip = sound.GetClip();
            Stop(slot);
            _slots[slot] = new VoiceSlot
            {
                Owner = ship, Player = owner, Sound = sound, Position = position, Emitter = emitter,
                FollowsEmitter = emitter != null, Loop = loop, IsEngine = isEngine, IsWeapon = isWeapon,
                Gain = gain, Level = gain, Pan = pan,
                VolumeScale = scale, EndsAt = _time + (loop ? lease : clip.length / pitch)
            };
            AudioSource source = _sources.Sfx[slot];
            source.pitch = pitch;
            source.spatialBlend = 0f;
            source.priority = sound.LocalFeedback ? 48 : 128;
            _audioService.Play(source, clip, 0f, loop);
            _cooldowns[sound] = _clock.Elapsed + sound.Cooldown;
            if (throttleStart) _starts.Enqueue(_time);
            _mixDirty = true;
            return true;
        }

        private int FindSlot(ShipSfxHandle ship, SfxProfile sound, float gain, bool isEngine)
        {
            int ownerCount = 0, soundCount = 0, engineCount = 0, free = -1;
            for (int i = 0; i < _slots.Length; i++)
            {
                VoiceSlot slot = _slots[i];
                if (slot.Sound == null) { free = i; continue; }
                // Engines have their own budget, so a ship's weapons never silence its engine and vice versa.
                if (slot.Owner == ship && !slot.IsEngine) ownerCount++;
                if (slot.Sound == sound) soundCount++;
                if (slot.IsEngine) engineCount++;
            }
            bool ownerCap = ship != null && !isEngine && ownerCount >= _data.PerShipVoices;
            bool soundCap = soundCount >= sound.MaxInstances;
            bool engineCap = isEngine && engineCount >= _data.EngineVoices;
            if (free >= 0 && !ownerCap && !soundCap && !engineCap) return free;
            // Priority decides; camera gain only breaks ties. A voice the camera has silenced goes first.
            int victim = -1;
            bool victimSilent = false;
            float victimPriority = sound.Priority, victimGain = gain;
            for (int i = 0; i < _slots.Length; i++)
            {
                VoiceSlot slot = _slots[i];
                if (slot.Sound == null || ownerCap && (slot.Owner != ship || slot.IsEngine) ||
                    soundCap && slot.Sound != sound || engineCap && !slot.IsEngine) continue;
                bool silent = slot.Gain * slot.VolumeScale < MIN_AUDIBLE_GAIN;
                if (victimSilent && (!silent || slot.Sound.Priority >= victimPriority)) continue;
                if (!silent && (slot.Sound.Priority > victimPriority ||
                    slot.Sound.Priority == victimPriority && slot.Gain >= victimGain)) continue;
                victim = i;
                victimSilent = silent;
                victimPriority = slot.Sound.Priority;
                victimGain = slot.Gain;
            }
            return victim;
        }

        public bool TryPlayVoice(AudioClip clip, bool interruptChatter = false)
        {
            float now = _clock.Elapsed;
            if (!CanPlayVoice(now, interruptChatter)) return false;
            PlayVoice(clip, now);
            return true;
        }

        public void TryPlayAlarmVoice(ShipVoiceSet voices)
        {
            float now = _clock.Elapsed;
            if (!CanPlayVoice(now)) return;
            AudioClip clip = voices.GetAlarm(_lastAlarm);
            PlayVoice(clip, now);
            _lastAlarm = clip;
        }

        private bool CanPlayVoice(float now, bool interruptChatter = false) =>
            !_disposed && !_interfaceSfx.IsAnnouncing &&
            (interruptChatter || !_sources.Voice.isPlaying && now >= _voiceReadyAt);

        private void PlayVoice(AudioClip clip, float now)
        {
            _audioService.Play(_sources.Voice, clip, _data.VoiceVolume, false);
            _voiceReadyAt = now + _data.VoiceCooldown;
            _mixDirty = true;
        }

        public void Tick()
        {
            if (_disposed) return;
            bool paused = Time.timeScale == 0f;
            _audioService.SetGamePaused(paused);
            UpdateTime();
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Sound == null) continue;
                _mixDirty = true;
                if (_slots[i].FollowsEmitter)
                {
                    if (_slots[i].Emitter == null) { Stop(i); continue; }
                    _slots[i].Position = _slots[i].Emitter.position;
                }
                if (!_slots[i].Sound.LocalFeedback)
                    _slots[i].Gain = GetGain(_slots[i].Player, _slots[i].Owner, _slots[i].Position,
                        _slots[i].IsEngine, out _slots[i].Pan);
                _slots[i].Level = Mathf.MoveTowards(_slots[i].Level, _slots[i].Gain,
                    Time.unscaledDeltaTime / GAIN_FADE_TIME);
                // One-shots keep running silently off-screen so they return when the camera does.
                if (_time >= _slots[i].EndsAt || _slots[i].Loop &&
                    _slots[i].Level * _slots[i].VolumeScale < MIN_AUDIBLE_GAIN &&
                    _slots[i].Gain * _slots[i].VolumeScale < MIN_AUDIBLE_GAIN)
                    Stop(i);
            }
        }

        public void LateTick()
        {
            if (_disposed) return;
            if (_interfaceSfx.IsAnnouncing && _sources.Voice.isPlaying) _audioService.Stop(_sources.Voice);
            if (!_hasDuckState || (_sources.Voice.isPlaying || _interfaceSfx.IsAnnouncing) != _voiceDucking) _mixDirty = true;
            if (!_mixDirty) return;
            ApplyMix();
            _mixDirty = false;
        }

        private void UpdateTime()
        {
            if (_timeFrame == Time.frameCount) return;
            _timeFrame = Time.frameCount;
            if (Time.timeScale != 0f) _time += Time.unscaledDeltaTime;
        }

        private void ApplyMix()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var scope = BattleProfilerMarkers.SfxApplyMix.Auto();
#endif
            // Unrelated sounds add by power, so each budget is normalized by the root of its summed squares.
            // Engines, weapons and everything else (cues, impacts, explosions) have separate budgets,
            // so the number of guns firing never lowers the cues the player must hear.
            float power = 0f, enginePower = 0f, weaponPower = 0f;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Sound == null || _slots[i].Sound.LocalFeedback) continue;
                float volume = GetVolume(_slots[i]);
                if (_slots[i].IsEngine) enginePower += volume * volume;
                else if (_slots[i].IsWeapon) weaponPower += volume * volume;
                else power += volume * volume;
            }
            float now = Time.unscaledTime;
            float blend = _hasMix ? 1f - Mathf.Exp(-(now - _mixAppliedAt) / MIX_SMOOTH_TIME) : 1f;
            _mix = Settle(_mix, GetMix(power, MAX_MIX_VOLUME), blend);
            _engineMix = Settle(_engineMix, GetMix(enginePower, MAX_MIX_VOLUME), blend);
            _weaponMix = Settle(_weaponMix, GetMix(weaponPower, WEAPON_MIX_VOLUME), blend);
            _mixAppliedAt = now;
            _hasMix = true;
            bool voiceDucking = _sources.Voice.isPlaying || _interfaceSfx.IsAnnouncing;
            if (!_hasDuckState || voiceDucking != _voiceDucking)
            {
                _mixer.SetFloat(SFX_DUCK_VOLUME_PARAMETER,voiceDucking ? 20f * Mathf.Log10(_data.VoiceDuckGain) : 0f);
                _music.SetVoiceDucking(voiceDucking);
                _voiceDucking = voiceDucking;
                _hasDuckState = true;
            }
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Sound == null) continue;
                float mix = _slots[i].Sound.LocalFeedback ? 1f
                    : _slots[i].IsEngine ? _engineMix : _slots[i].IsWeapon ? _weaponMix : _mix;
                _sources.Sfx[i].volume = GetVolume(_slots[i]) * mix;
                _sources.Sfx[i].panStereo = _slots[i].Pan;
            }
        }

        private static float GetMix(float power, float budget) => Mathf.Min(1f, budget / Mathf.Sqrt(power));

        // Drops at once so a new burst never peaks over its budget; recovers smoothly so it does not pump.
        private static float Settle(float current, float target, float blend) =>
            target <= current ? target : Mathf.Lerp(current, target, blend);

        private float GetVolume(VoiceSlot slot) => slot.Sound.Volume * slot.VolumeScale * slot.Level *
            Mathf.Clamp01((slot.EndsAt - _time) / FADE_TIME);

        private float GetGain(PlayerId owner, ShipSfxHandle ship, Vector3 position, bool isEngine, out float pan)
        {
            Vector3 viewport = _cameraService.WorldToViewportPoint(position);
            pan = Mathf.Clamp((viewport.x - 0.5f) * 1.6f, -0.8f, 0.8f);
            if (viewport.z <= 0f || !_localPlayer.IsFriendly(owner) &&
                (ship != null && ship.IsCloaked || !(ship != null && _entities.TryGetEntity(ship.Id, out IEntity entity)
                    ? _visionService.IsVisible(_localPlayer.Id, entity)
                    : _visionService.IsVisible(_localPlayer.Id, position)))) return 0f;
            // Two-argument Max: the params overload allocates an array on every call.
            float outside = Mathf.Max(Mathf.Max(0f, Mathf.Max(-viewport.x, viewport.x - 1f)),
                Mathf.Max(-viewport.y, viewport.y - 1f));
            float edge = Mathf.Clamp01(Vector2.Distance(new Vector2(viewport.x, viewport.y),
                new Vector2(0.5f, 0.5f)) / Mathf.Sqrt(0.5f));
            float gain = Mathf.Lerp(1f, _data.EdgeGain, edge) *
                (1f - Mathf.Clamp01(outside / _data.OffscreenMargin));
            float zoom = Mathf.InverseLerp(_cameraData.ZoomRange.Min, _cameraData.ZoomRange.Max,
                Mathf.Abs(_cameraService.CameraPosition.y - position.y));
            return gain * Mathf.Lerp(1f, isEngine ? _data.EngineMinZoomGain : _data.MinZoomGain, zoom);
        }

        public void ReleaseShip(ShipSfxHandle ship, SfxProfile explosion = null, Vector3 position = default)
        {
            if (_disposed) return;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Owner != ship) continue;
                _mixDirty = true;
                _slots[i].EndsAt = Mathf.Min(_slots[i].EndsAt, _time + FADE_TIME);
                _slots[i].FollowsEmitter = false;
                _slots[i].Emitter = null;
            }
            if (explosion != null)
                Request(ship.Owner, ship, explosion, position, null, false, 1f, 1f, 0f, destruction: true);
        }

        private void Stop(int index)
        {
            _audioService.Stop(_sources.Sfx[index]);
            _slots[index] = default;
            _mixDirty = true;
        }

        private struct VoiceSlot
        {
            public ShipSfxHandle Owner;
            public PlayerId Player;

            public SfxProfile Sound;
            public Transform Emitter;

            public Vector3 Position;

            public float EndsAt;
            public float Gain;
            public float Level;
            public float VolumeScale;
            public float Pan;

            public bool Loop;
            public bool IsEngine;
            public bool IsWeapon;
            public bool FollowsEmitter;
        }
    }
}
