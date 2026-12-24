using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// Bay reserves and the launch timer; disabled bays follow from the restored hangar hardpoints.
    /// <see cref="Bays"/> records each bay's squadron type and starting stock when saved, so a load can match bays
    /// after the ship's hangar data changes. Saves written before it existed have no bays.
    /// </summary>
    [Serializable]
    public sealed class HangarSave
    {
        [SerializeField] private int[] reserve = Array.Empty<int>();
        [SerializeField] private float cooldown;
        [SerializeField] private LaunchedSquadronSave[] launched = Array.Empty<LaunchedSquadronSave>();
        [SerializeField] private HangarBaySave[] bays = Array.Empty<HangarBaySave>();

        public int[] Reserve => reserve;
        public float Cooldown => cooldown;
        public LaunchedSquadronSave[] Launched => launched;
        public HangarBaySave[] Bays => bays;

        public static HangarSave Create(int[] reserve, float cooldown, LaunchedSquadronSave[] launched) =>
            new HangarSave { reserve = reserve, cooldown = cooldown, launched = launched };

        public static HangarSave Create(int[] reserve, float cooldown, LaunchedSquadronSave[] launched, HangarBaySave[] bays) =>
            new HangarSave { reserve = reserve, cooldown = cooldown, launched = launched, bays = bays };
    }
}
