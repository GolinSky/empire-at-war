using System;
using System.Collections.Generic;
using System.Globalization;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// Everything of a battle that decides which assets <see cref="BattleAssetPreload"/> loads: the mode, the factions
    /// of all slots, the factions whose reinforcement previews load (human and hosted players), the features whose
    /// structures load and whether a save is restored. Two battles with equal keys share one preload; map, seed, planet
    /// and the other features do not matter.
    /// </summary>
    public readonly struct BattlePreloadKey : IEquatable<BattlePreloadKey>
    {
        private const string PART_SEPARATOR = "|";
        private const string FACTION_SEPARATOR = ",";
        private const BattleFeatures ASSET_FEATURES = BattleFeatures.DefendPlatforms | BattleFeatures.MiningSites;

        private readonly string _value;

        public BattlePreloadKey(BattleDefinition battle, bool restoresSave)
        {
            var factions = new SortedSet<int>();
            foreach (PlayerSlot slot in battle.Slots) factions.Add((int)slot.Faction);
            var previewFactions = new SortedSet<int>();
            foreach (BattlePlayer player in battle.Players)
            {
                if (player.Role == PlayerRole.Human || player.IsHosted) previewFactions.Add((int)player.Slot.Faction);
            }

            _value = string.Join(PART_SEPARATOR, ((int)battle.Mode).ToString(CultureInfo.InvariantCulture),
                string.Join(FACTION_SEPARATOR, factions), string.Join(FACTION_SEPARATOR, previewFactions),
                ((int)(battle.Features & ASSET_FEATURES)).ToString(CultureInfo.InvariantCulture),
                restoresSave ? "1" : "0");
        }

        public bool Equals(BattlePreloadKey other) => _value == other._value;

        public override bool Equals(object obj) => obj is BattlePreloadKey other && Equals(other);

        public override int GetHashCode() => _value == null ? 0 : _value.GetHashCode();

        public override string ToString() => _value;
    }
}
