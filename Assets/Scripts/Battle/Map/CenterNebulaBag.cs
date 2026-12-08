using System;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Shuffle bag deciding the center nebula on flagged planets: every <see cref="BAG_SIZE"/> draws hold
    /// exactly <see cref="CENTER_CARDS"/> true results in random order, so a short run of battles already matches
    /// the intended share instead of converging only over thousands of independent rolls.</summary>
    [Serializable]
    public sealed class CenterNebulaBag
    {
        public const int BAG_SIZE = 4;
        public const int CENTER_CARDS = 1;
        [SerializeField] private int cardsLeft;
        [SerializeField] private int centersLeft;

        /// <summary>Draws one card without replacement; an empty bag refills first.</summary>
        public bool Draw(Random random)
        {
            if (cardsLeft <= 0)
            {
                cardsLeft = BAG_SIZE;
                centersLeft = CENTER_CARDS;
            }
            bool center = random.Next(cardsLeft) < centersLeft;
            cardsLeft--;
            if (center) centersLeft--;
            return center;
        }
    }
}
