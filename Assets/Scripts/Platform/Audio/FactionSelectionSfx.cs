using System;
using UnityEngine;

namespace EmpireAtWar.Platform.Audio
{
    /// <summary>
    /// The menu sound of one faction. It names the faction by key: a reference from this scene-loaded data would put a
    /// second copy of the faction definition into the player build.
    /// </summary>
    [Serializable]
    public sealed class FactionSelectionSfx
    {
        [Tooltip("Key of the faction definition.")]
        [SerializeField] private string factionKey;
        [SerializeField] private AudioClip clip;

        public string FactionKey => factionKey;
        public AudioClip Clip => clip;
    }
}
