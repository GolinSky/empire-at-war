using System;
using System.Collections.Generic;
using System.IO;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>
    /// Fits a saved hangar to the unit's current bays, so changing a carrier's bays does not break its saves.
    /// Saved bays match current bays by squadron type, in bay order, each saved bay used once; a save without bay
    /// types matches by position. A matched bay keeps the squadrons already spent; a new bay starts full.
    /// A launched squadron whose bay is gone stays in the battle without a bay.
    /// </summary>
    internal static class HangarBayFit
    {
        /// <returns>The saved hangar itself when it already fits; otherwise a new one, or null when the unit has no bays.</returns>
        public static HangarSave Fit(HangarSave saved, IReadOnlyList<HangarBay> bays, long entityId,
            out int releasedSquadrons)
        {
            releasedSquadrons = 0;
            if (bays.Count == 0)
            {
                if (saved != null) releasedSquadrons = saved.Launched.Length;
                return null;
            }
            if (saved == null)
                return HangarSave.Create(StartingStock(bays), 0f, Array.Empty<LaunchedSquadronSave>(), ToSave(bays));
            if (saved.Reserve == null)
                throw new InvalidDataException($"Saved hangar on entity {entityId} has no bay reserves.");
            HangarBay[] savedBays = Array.ConvertAll(saved.Bays, save => save.ToBay());
            bool hasShape = savedBays.Length > 0;
            if (hasShape && savedBays.Length != saved.Reserve.Length)
                throw new InvalidDataException(
                    $"Saved hangar on entity {entityId} lists {savedBays.Length} bays but {saved.Reserve.Length} reserves.");
            if (hasShape ? SameShape(savedBays, bays) : saved.Reserve.Length == bays.Count)
                return saved;

            int[] savedToCurrent = hasShape ? MatchByType(savedBays, bays) : MatchByPosition(saved.Reserve.Length, bays.Count);
            int[] reserve = StartingStock(bays);
            for (int savedBay = 0; savedBay < savedToCurrent.Length; savedBay++)
            {
                int remaining = saved.Reserve[savedBay];
                if (remaining < 0)
                    throw new InvalidDataException($"Negative hangar reserve at bay {savedBay} on entity {entityId}.");
                int bay = savedToCurrent[savedBay];
                if (bay < 0) continue;
                // Without the saved starting stock the spent count is unknown: keep what was left, within the new stock.
                reserve[bay] = hasShape
                    ? Math.Max(0, bays[bay].Reserve - Math.Max(0, savedBays[savedBay].Reserve - remaining))
                    : Math.Min(remaining, bays[bay].Reserve);
            }

            var launched = new List<LaunchedSquadronSave>(saved.Launched.Length);
            foreach (LaunchedSquadronSave squadron in saved.Launched)
            {
                if (squadron.Bay < 0 || squadron.Bay >= savedToCurrent.Length)
                    throw new InvalidDataException($"Invalid hangar bay {squadron.Bay} on entity {entityId}.");
                int bay = savedToCurrent[squadron.Bay];
                if (bay < 0) releasedSquadrons++;
                else launched.Add(LaunchedSquadronSave.Create(squadron.SquadronId, bay));
            }
            return HangarSave.Create(reserve, saved.Cooldown, launched.ToArray(), ToSave(bays));
        }

        private static bool SameShape(HangarBay[] saved, IReadOnlyList<HangarBay> bays)
        {
            if (saved.Length != bays.Count) return false;
            for (int i = 0; i < saved.Length; i++)
                if (saved[i].SquadronType != bays[i].SquadronType || saved[i].Reserve != bays[i].Reserve) return false;
            return true;
        }

        private static int[] MatchByType(HangarBay[] saved, IReadOnlyList<HangarBay> bays)
        {
            int[] savedToCurrent = new int[saved.Length];
            bool[] taken = new bool[bays.Count];
            for (int savedBay = 0; savedBay < saved.Length; savedBay++)
            {
                savedToCurrent[savedBay] = -1;
                for (int bay = 0; bay < bays.Count; bay++)
                {
                    if (taken[bay] || bays[bay].SquadronType != saved[savedBay].SquadronType) continue;
                    taken[bay] = true;
                    savedToCurrent[savedBay] = bay;
                    break;
                }
            }
            return savedToCurrent;
        }

        private static int[] MatchByPosition(int savedCount, int currentCount)
        {
            int[] savedToCurrent = new int[savedCount];
            for (int i = 0; i < savedCount; i++) savedToCurrent[i] = i < currentCount ? i : -1;
            return savedToCurrent;
        }

        private static int[] StartingStock(IReadOnlyList<HangarBay> bays)
        {
            int[] stock = new int[bays.Count];
            for (int i = 0; i < stock.Length; i++) stock[i] = bays[i].Reserve;
            return stock;
        }

        private static HangarBaySave[] ToSave(IReadOnlyList<HangarBay> bays)
        {
            var saved = new HangarBaySave[bays.Count];
            for (int i = 0; i < saved.Length; i++)
            {
                saved[i] = HangarBaySave.From(bays[i]);
            }

            return saved;
        }
    }
}
