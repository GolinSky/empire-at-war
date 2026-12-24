using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;

// Global namespace, as UnitKeysSetUp: the game fills the faction keys at project start, which Edit Mode tests skip.
[SetUpFixture]
public sealed class FactionLogKeysSetUp
{
    [OneTimeSetUp]
    public void RegisterKeys()
    {
        foreach (FactionDefinition faction in TestFactionCatalog.Load().Factions)
        {
            FactionLogKeys.Register(faction.Id, faction.Key);
        }
    }
}
