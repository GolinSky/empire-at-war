namespace EmpireAtWar.Battle.Flow
{
    /// <summary>The per-player scopes of a battle (built by Composition).</summary>
    public interface IPlayerScopes
    {
        /// <summary>Builds a scope for every player in the roster.</summary>
        void Rebuild();

        /// <summary>Hands an abandoned player's units to an AI scope.</summary>
        void ReplaceWithAi(BattlePlayer ai);

        void DisposeAll();
    }
}
