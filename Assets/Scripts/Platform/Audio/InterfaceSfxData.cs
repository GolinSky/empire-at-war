using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Platform.Audio
{
    [CreateAssetMenu(fileName = "InterfaceSfxData", menuName = "Data/Audio/Interface SFX")]
    public sealed class InterfaceSfxData : Data
    {
        [SerializeField] private AudioClip rejected;
        [SerializeField] private SuperWeaponSfx[] superWeapons = System.Array.Empty<SuperWeaponSfx>();
        [SerializeField] private AudioClip abilityCanceled;
        [SerializeField] private DictionaryWrapper<FactionType, FactionAnnouncerSet> factionAnnouncers;

        [Header("Menu Faction Selection")]
        [Tooltip("Played in the menu for a faction without its own row below.")]
        [SerializeField] private AudioClip defaultFactionSelection;
        [SerializeField] private FactionSelectionSfx[] factionSelections = System.Array.Empty<FactionSelectionSfx>();

        public AudioClip Rejected => rejected;
        public SuperWeaponSfx GetSuperWeapon(SuperWeaponType type) =>
            System.Array.Find(superWeapons, sounds => sounds.SuperWeapon == type)
            ?? throw new System.ArgumentOutOfRangeException(nameof(type), type, "No announcements for this super weapon.");
        public AudioClip AbilityCanceled => abilityCanceled;
        public FactionAnnouncerSet GetAnnouncer(FactionType faction) => factionAnnouncers.Dictionary[faction];

        public AudioClip GetFactionSelection(string factionKey)
        {
            foreach (FactionSelectionSfx selection in factionSelections)
            {
                if (selection.FactionKey == factionKey)
                {
                    return selection.Clip;
                }
            }

            return defaultFactionSelection;
        }
    }
}
