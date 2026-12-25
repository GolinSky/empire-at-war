using System;
using System.Collections.Generic;
using System.IO;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Platform.Saves;

namespace EmpireAtWar.Game.Saves
{
    /// <summary>Carrier hangars saved before the hangar rebalance and the carrier lineup change.</summary>
    public sealed class HangarStockMigration : ISaveMigrationStep
    {
        public int Order => 10;

        public bool TryMigrateHangar(UnitSave unit, IReadOnlyList<HangarBay> bays, int version, out HangarSave migrated)
        {
            ShipType shipType = unit.UnitType.ShipType;
            int[] oldStock = version == BattleSaveHeader.PRE_HANGAR_REBALANCE_VERSION
                ? GetVersion4Stock(shipType)
                : Array.Empty<int>();
            if (oldStock.Length == 0)
                oldStock = GetVersion5Stock(shipType);
            if (oldStock.Length == 0)
            {
                migrated = null;
                return false;
            }

            HangarSave hangar = unit.Hangar;
            if (hangar == null || hangar.Reserve == null || hangar.Reserve.Length != oldStock.Length)
                throw new InvalidDataException($"Expected {oldStock.Length} version {version} hangar bays for entity {unit.Id}.");

            var launchedSquadrons = new LaunchedSquadronSave[hangar.Launched.Length];
            for (int i = 0; i < launchedSquadrons.Length; i++)
            {
                LaunchedSquadronSave launched = hangar.Launched[i];
                if (launched.Bay < 0 || launched.Bay >= oldStock.Length)
                    throw new InvalidDataException($"Invalid version {version} hangar bay {launched.Bay} on entity {unit.Id}.");
                // A wing from a retired bay stays active and counts against the remaining hangar.
                int bay = Math.Min(launched.Bay, bays.Count - 1);
                launchedSquadrons[i] = LaunchedSquadronSave.Create(launched.SquadronId, bay);
            }

            int[] remaining = new int[bays.Count];
            for (int bay = 0; bay < oldStock.Length; bay++)
            {
                int savedRemaining = hangar.Reserve[bay];
                if (savedRemaining < 0)
                    throw new InvalidDataException($"Negative version {version} hangar reserve at bay {bay} on entity {unit.Id}.");
                if (bay < remaining.Length)
                {
                    int spent = Math.Max(0, oldStock[bay] - savedRemaining);
                    remaining[bay] = Math.Max(0, bays[bay].Reserve - spent);
                }
            }
            for (int bay = oldStock.Length; bay < bays.Count; bay++)
                remaining[bay] = bays[bay].Reserve;

            migrated = HangarSave.Create(remaining, hangar.Cooldown, launchedSquadrons);
            return true;
        }

        // Bay order and starting stock before this lineup change.
        private static int[] GetVersion5Stock(ShipType shipType) => shipType switch
        {
            KnownShips.RESURGENT => new[] { 6, 4, 7 },
            KnownShips.ISDI or KnownShips.ISDII or KnownShips.CHIMAERA or KnownShips.DEVASTATOR => new[] { 5, 3, 4 },
            KnownShips.IMPERIAL_VENATOR => new[] { 5, 4, 3 },
            KnownShips.INTERDICTOR_STAR_DESTROYER => new[] { 15 },
            KnownShips.GLADIATOR => new[] { 3, 2, 2, 2, 2, 2 },
            KnownShips.QUASAR_FIRE => new[] { 3, 2, 2 },
            KnownShips.HOME_ONE or KnownShips.VISCOUNT_DREADNOUGHT => new[] { 7, 6, 5 },
            KnownShips.VISCOUNT_PROTOTYPE => new[] { 11, 9 },
            KnownShips.MC80_INDEPENDENCE => new[] { 5, 5, 4 },
            KnownShips.ENDURANCE or KnownShips.MC80_JUSTICE => new[] { 4, 3, 2 },
            KnownShips.BOTHAN_ASSAULT_CRUISER or KnownShips.LIBERATOR or KnownShips.NEBULON_B => new[] { 2, 2, 1 },
            _ => Array.Empty<int>()
        };

        // Starting reserves before the rebalance, in their original serialized bay order.
        private static int[] GetVersion4Stock(ShipType shipType) => shipType switch
        {
            KnownShips.WAVECREST => new[] { 3 },
            KnownShips.BULWARK => new[] { 4, 2 },
            KnownShips.GLADIATOR => new[] { 10, 10, 10, 10, 10, 10 },
            KnownShips.EXECUTOR or KnownShips.BOTHAN_ASSAULT_CRUISER or KnownShips.CORELLIAN_BATTLECRUISER or
                KnownShips.DAUNTLESS or KnownShips.HOME_ONE or KnownShips.MC75_PROFUNDITY or KnownShips.MC80_INDEPENDENCE or
                KnownShips.NEBULA or KnownShips.QUASAR_FIRE or KnownShips.IMPERATOR or KnownShips.MANDATOR or KnownShips.RESOLUTE or
                KnownShips.ROTHANA => new[] { 20, 20 },
            KnownShips.INVINCIBLE or KnownShips.LUCREHULK or KnownShips.PROVIDENCE => new[] { 20, 20, 20 },
            KnownShips.ACCLAMATOR or KnownShips.ACCLAMATOR_ASSAULT or KnownShips.CAPTOR or KnownShips.ENDURANCE or
                KnownShips.IMPERIAL_VENATOR or KnownShips.LIBERATOR or KnownShips.VENATOR or KnownShips.VENATOR_II => new[] { 40, 40, 40 },
            KnownShips.ISDI or KnownShips.ISDII => new[] { 80, 80, 80 },
            _ => Array.Empty<int>()
        };
    }
}
