using System;
using System.Collections.Generic;
using System.IO;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Platform.Saves
{
    internal static class HangarStockMigration
    {
        public static bool TryMigrate(UnitSave unit, IReadOnlyList<HangarBay> bays, int version, out HangarSave migrated)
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
            ShipType.Resurgent => new[] { 6, 4, 7 },
            ShipType.ISDI or ShipType.ISDII or ShipType.Chimaera or ShipType.Devastator => new[] { 5, 3, 4 },
            ShipType.ImperialVenator => new[] { 5, 4, 3 },
            ShipType.InterdictorStarDestroyer => new[] { 15 },
            ShipType.Gladiator => new[] { 3, 2, 2, 2, 2, 2 },
            ShipType.QuasarFire => new[] { 3, 2, 2 },
            ShipType.HomeOne or ShipType.ViscountDreadnought => new[] { 7, 6, 5 },
            ShipType.ViscountPrototype => new[] { 11, 9 },
            ShipType.MC80Independence => new[] { 5, 5, 4 },
            ShipType.Endurance or ShipType.MC80Justice => new[] { 4, 3, 2 },
            ShipType.BothanAssaultCruiser or ShipType.Liberator or ShipType.NebulonB => new[] { 2, 2, 1 },
            _ => Array.Empty<int>()
        };

        // Starting reserves before the rebalance, in their original serialized bay order.
        private static int[] GetVersion4Stock(ShipType shipType) => shipType switch
        {
            ShipType.Wavecrest => new[] { 3 },
            ShipType.Bulwark => new[] { 4, 2 },
            ShipType.Gladiator => new[] { 10, 10, 10, 10, 10, 10 },
            ShipType.Executor or ShipType.BothanAssaultCruiser or ShipType.CorellianBattlecruiser or
                ShipType.Dauntless or ShipType.HomeOne or ShipType.MC75Profundity or ShipType.MC80Independence or
                ShipType.Nebula or ShipType.QuasarFire or ShipType.Imperator or ShipType.Mandator or ShipType.Resolute or
                ShipType.Rothana => new[] { 20, 20 },
            ShipType.Invincible or ShipType.Lucrehulk or ShipType.Providence => new[] { 20, 20, 20 },
            ShipType.Acclamator or ShipType.AcclamatorAssault or ShipType.Captor or ShipType.Endurance or
                ShipType.ImperialVenator or ShipType.Liberator or ShipType.Venator or ShipType.VenatorII => new[] { 40, 40, 40 },
            ShipType.ISDI or ShipType.ISDII => new[] { 80, 80, 80 },
            _ => Array.Empty<int>()
        };
    }
}
