using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;
using UnityEngine.Audio;

namespace EmpireAtWar.Platform.Audio
{
    public sealed class MenuFactionSfxService : IMenuFactionSfxService, IInitializable, ILateDisposable
    {
        private readonly InterfaceSfxData _data;
        private readonly IAudioService _audio;
        private readonly AudioMixer _mixer;
        private readonly FactionCatalog _factions;
        private GameObject _root;
        private AudioSource _source;

        public MenuFactionSfxService(InterfaceSfxData data, IAudioService audio, AudioMixer mixer, FactionCatalog factions)
        {
            _data = data;
            _audio = audio;
            _mixer = mixer;
            _factions = factions;
        }

        public void Initialize()
        {
            _root = new GameObject("Menu Faction Audio");
            _source = _root.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;
            _source.outputAudioMixerGroup = _mixer.FindMatchingGroups("Sfx").Single(group => group.name == "Sfx");
        }

        public void PlaySelection(FactionType faction) =>
            _audio.Play(_source, _data.GetFactionSelection(_factions.Get(faction).Key), 1f, false);

        public void LateDispose()
        {
            if (Application.isPlaying) Object.Destroy(_root);
            else Object.DestroyImmediate(_root);
        }
    }
}
