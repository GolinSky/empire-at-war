using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using EmpireAtWar.Battle.Players;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Platform.Audio
{
    [Serializable]
    public class MusicData:DictionaryWrapper<FactionType, List<AssetReferenceT<AudioClip>>> {}
}