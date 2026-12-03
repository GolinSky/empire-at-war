using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Scenes;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace EmpireAtWar.Platform.Audio
{
    
    [CreateAssetMenu(fileName = nameof(MusicAudioData), menuName = "Data/Audio/Music")]
    public class MusicAudioData:Data
    {
        [SerializeField] private List<AssetReferenceT<AudioClip>> menuMusicData;
        [SerializeField] private MusicData battleMusicData;

        public List<AssetReferenceT<AudioClip>> GetMusicList(SceneType sceneType, FactionType factionType)
        {
            if (sceneType == SceneType.MainMenu)
            {
                return menuMusicData;
            }

            return battleMusicData.Dictionary[factionType];
        }
    }
}