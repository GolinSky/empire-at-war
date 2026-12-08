using System;
using System.IO;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Decides, when a new skirmish starts, whether a hazard holds the main relay: 30% on planets with
    /// <see cref="PlanetMapProfileEntry.NebulaOnMainRelay"/>, 5% elsewhere, drawn from the player's
    /// <see cref="CenterNebulaBag"/>; the result travels in the map setup, so saves and online clients rebuild the same map.</summary>
    public sealed class CenterNebulaPicker
    {
        private readonly MapGenerationSettings _settings;
        private readonly ICenterNebulaBagStore _store;

        public CenterNebulaPicker(MapGenerationSettings settings, ICenterNebulaBagStore store)
        {
            _settings = settings;
            _store = store;
        }

        public bool Draw(PlanetType planet)
        {
            CenterNebulaBag bag = _store.Load();
            bool center = bag.Draw(new Random(Guid.NewGuid().GetHashCode()),
                _settings.Profiles.Get(planet).NebulaOnMainRelay);
            try
            {
                _store.Save(bag);
            }
            // The bag only evens out the share across battles; an unsaved draw costs fairness, not the battle.
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not save the center nebula bag: {exception.Message}");
            }
            return center;
        }
    }
}
