using System;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Shuffle bags deciding whether a hazard holds the map center: every full bag holds an exact number of
    /// center cards in random order, so a short run of battles already matches the intended share instead of
    /// converging only over thousands of independent rolls. Planets flagged
    /// <see cref="PlanetMapProfileEntry.NebulaOnMainRelay"/> draw 3 in 10; every other planet 1 in 20.</summary>
    [Serializable]
    public sealed class CenterNebulaBag
    {
        public const int FLAGGED_BAG_SIZE = 10;
        public const int FLAGGED_CENTER_CARDS = 3;
        public const int PLAIN_BAG_SIZE = 20;
        public const int PLAIN_CENTER_CARDS = 1;
        [SerializeField] private Deck flagged = new Deck();
        [SerializeField] private Deck plain = new Deck();

        /// <summary>Draws one card without replacement from the planet's bag; an empty bag refills first.</summary>
        public bool Draw(Random random, bool flaggedPlanet)
        {
            return flaggedPlanet
                ? flagged.Draw(random, FLAGGED_BAG_SIZE, FLAGGED_CENTER_CARDS)
                : plain.Draw(random, PLAIN_BAG_SIZE, PLAIN_CENTER_CARDS);
        }

        [Serializable]
        private sealed class Deck
        {
            [SerializeField] private int cardsLeft;
            [SerializeField] private int centersLeft;

            public bool Draw(Random random, int size, int centerCards)
            {
                if (cardsLeft <= 0)
                {
                    cardsLeft = size;
                    centersLeft = centerCards;
                }
                bool center = random.Next(cardsLeft) < centersLeft;
                cardsLeft--;
                if (center) centersLeft--;
                return center;
            }
        }
    }
}
