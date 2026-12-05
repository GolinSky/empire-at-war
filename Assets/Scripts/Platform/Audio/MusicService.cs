using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Scenes;

namespace EmpireAtWar.Platform.Audio
{
    public sealed class MusicService : IMusicService, IInitializable, ITickable, ILateDisposable
    {
        private const float MUSIC_FADE_DURATION = 1f;
        private const float VOICE_DUCK_GAIN = 0.2f;

        public const string SOURCE_KEY = "MusicSource";

        private readonly ISceneService _sceneService;
        private readonly IGameModelObserver _gameModelObserver;
        private readonly IAudioService _audioService;
        private readonly IOnlineLocalSlot _onlineSlot;

        private readonly MusicAudioData _musicAudioData;
        private readonly AudioSource _audioSource;
        private readonly System.Random _random = new System.Random();
        private List<AssetReferenceT<AudioClip>> _clips;
        private AssetReferenceT<AudioClip> _track;
        private AsyncOperationHandle<AudioClip> _load;

        private readonly float _volume;
        private float _fadeDuration;
        private float _fadeVolume;
        private float _duckGain = 1f;

        private bool _playing;
        private bool _started;
        private bool _fadingOut;

        public MusicService(ISceneService sceneService, IAssetService assetService, IGameModelObserver gameModelObserver,
            IAudioService audioService, AudioMixer mixer, IOnlineLocalSlot onlineSlot)
        {
            _onlineSlot = onlineSlot;
            _sceneService = sceneService;
            _gameModelObserver = gameModelObserver;
            _audioService = audioService;
            _musicAudioData = assetService.Load<MusicAudioData>(nameof(MusicAudioData));
            _audioSource = Object.Instantiate(assetService.LoadComponent<AudioSource>(SOURCE_KEY));
            _audioSource.outputAudioMixerGroup = mixer.FindMatchingGroups("Music").Single();
            _audioSource.ignoreListenerPause = true;
            _audioSource.priority = 224;
            _volume = _audioSource.volume;
            if (Application.isPlaying) Object.DontDestroyOnLoad(_audioSource.gameObject);
        }

        public void Initialize()
        {
            OnSceneLoad(_sceneService.TargetScene);
            _sceneService.OnSceneActivation += OnSceneLoad;
        }

        public void LateDispose()
        {
            // The project context only disposes on quit or Play Mode exit, when Unity also destroys the
            // DontDestroyOnLoad source in no guaranteed order; touching it here can hit a destroyed object.
            _sceneService.OnSceneActivation -= OnSceneLoad;
            ReleaseTrack();
            if (!Application.isPlaying) Object.DestroyImmediate(_audioSource.gameObject);
        }

        private void OnSceneLoad(SceneType scene)
        {
            if (scene == SceneType.Loading) return;
            FactionType faction = scene == SceneType.MainMenu ? default : LocalFaction();
            _clips = _musicAudioData.GetMusicList(scene, faction);
            if (_playing) _fadingOut = true;
            else PlayNext();
        }

        // Online line-ups hold several humans; this PC plays the faction of its own slot. Without a human
        // (simulation, spectated skirmish) the first player's faction plays.
        private FactionType LocalFaction()
        {
            IReadOnlyList<PlayerSlot> players = _gameModelObserver.Players;
            if (_gameModelObserver.GameMode == GameMode.BattleSimulation || players.All(slot => slot.IsAi))
                return players[0].Faction;
            if (_onlineSlot.TryGetLocalSlot(out PlayerId local)) return players.First(slot => slot.Id == local).Faction;
            return LineupRules.FindHuman(players).Faction;
        }

        private void PlayNext()
        {
            _audioService.Stop(_audioSource);
            _audioSource.clip = null;
            ReleaseTrack();
            _playing = false;
            _started = false;
            _fadingOut = false;
            if (_clips.Count == 0) return;
            _track = _clips[_random.Next(_clips.Count)];
            _load = _track.LoadAssetAsync();
            if (_load.IsDone) BeginLoadedTrack();
        }

        private void BeginLoadedTrack()
        {
            if (_load.Status != AsyncOperationStatus.Succeeded)
            {
                var error = new System.InvalidOperationException($"Failed to load music track '{_track.AssetGUID}'.", _load.OperationException);
                ReleaseTrack();
                throw error;
            }
            AudioClip clip = _load.Result;
            _fadeDuration = Mathf.Min(MUSIC_FADE_DURATION, clip.length * 0.5f);
            _audioService.Play(_audioSource, clip, 0f, false);
            _fadeVolume = 0f;
            _playing = true;
        }

        private void ReleaseTrack()
        {
            if (_track == null) return;
            _track.ReleaseAsset();
            _track = null;
            _load = default;
        }

        public void SetVoiceDucking(bool active)
        {
            _duckGain = active ? VOICE_DUCK_GAIN : 1f;
            // Tick applies the gain. Scope teardown can reset ducking after Unity destroyed the source.
        }

        public void Tick()
        {
            if (!_playing)
            {
                if (_track == null || !_load.IsDone) return;
                BeginLoadedTrack();
            }
            AudioClip clip = _audioSource.clip;
            if (clip.loadState == AudioDataLoadState.Failed)
                throw new System.InvalidOperationException($"Failed to load music clip '{clip.name}'.");
            // Only a deferred Play waits for audio data. The player releases a finished stream's data, so a
            // started track that reports Unloaded has ended and must advance instead of stalling here.
            if (!_started)
            {
                if (clip.loadState == AudioDataLoadState.Unloaded || clip.loadState == AudioDataLoadState.Loading) return;
                _started = true;
            }
            if (!_audioSource.isPlaying)
            {
                PlayNext();
                return;
            }
            float remaining = (clip.samples - _audioSource.timeSamples) / (float)clip.frequency;
            if (remaining <= _fadeDuration) _fadingOut = true;
            _fadeVolume = Mathf.MoveTowards(_fadeVolume, _fadingOut ? 0f : _volume,
                _volume * Time.unscaledDeltaTime / _fadeDuration);
            _audioSource.volume = _fadeVolume * _duckGain;
            if (_fadingOut && _fadeVolume == 0f) PlayNext();
        }
    }
}
