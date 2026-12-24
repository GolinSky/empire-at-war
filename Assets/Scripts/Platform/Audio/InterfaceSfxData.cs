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
        [SerializeField] private AudioClip orbitalAvailable;
        [SerializeField] private AudioClip orbitalBought;
        [SerializeField] private AudioClip orbitalFiring;
        [SerializeField] private AudioClip ionCharging;
        [SerializeField] private AudioClip ionAvailable;
        [SerializeField] private AudioClip ionFiring;
        [SerializeField] private AudioClip hypervelocityCharging;
        [SerializeField] private AudioClip hypervelocityAvailable;
        [SerializeField] private AudioClip hypervelocityFiring;
        [SerializeField] private AudioClip abilityCanceled;
        [SerializeField] private DictionaryWrapper<FactionType, FactionAnnouncerSet> factionAnnouncers;

        [Header("Menu Faction Selection")]
        [Tooltip("Played in the menu for a faction without its own row below.")]
        [SerializeField] private AudioClip defaultFactionSelection;
        [SerializeField] private FactionSelectionSfx[] factionSelections = System.Array.Empty<FactionSelectionSfx>();

        public AudioClip Rejected => rejected;
        public AudioClip GetOrbitalAvailable(SuperWeaponType type) => type switch
        {
            SuperWeaponType.IonCannon => ionAvailable,
            SuperWeaponType.HypervelocityGun => hypervelocityAvailable,
            SuperWeaponType.PlasmaCannon => orbitalAvailable,
            _ => throw new System.ArgumentOutOfRangeException(nameof(type), type, null)
        };
        public AudioClip GetOrbitalBought(SuperWeaponType type) => type switch
        {
            SuperWeaponType.IonCannon => ionCharging,
            SuperWeaponType.HypervelocityGun => hypervelocityCharging,
            SuperWeaponType.PlasmaCannon => orbitalBought,
            _ => throw new System.ArgumentOutOfRangeException(nameof(type), type, null)
        };
        public AudioClip GetOrbitalFiring(SuperWeaponType type) => type switch
        {
            SuperWeaponType.IonCannon => ionFiring,
            SuperWeaponType.HypervelocityGun => hypervelocityFiring,
            SuperWeaponType.PlasmaCannon => orbitalFiring,
            _ => throw new System.ArgumentOutOfRangeException(nameof(type), type, null)
        };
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
