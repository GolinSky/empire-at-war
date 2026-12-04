using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using System;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>Checks a whole battle definition: line-up, map capacity, money and player roles.</summary>
    public static class BattleDefinitionRules
    {
        public static void Validate(BattleDefinition definition)
        {
            var players = definition.Players;
            if (definition.Mode != GameMode.BattleSimulation)
                LineupRules.Validate(definition.Slots);
            else if (players.Count != 2 || players[0].Slot.Team == players[1].Slot.Team)
                throw new ArgumentException("Simulation requires two opposing sides.", nameof(definition));

            if (definition.Map.Type == MapType.Full && players.Count > MapSizeSettings.MaxPlayers(definition.Map.Size))
                throw new ArgumentException($"{definition.Map.Size} maps support at most {MapSizeSettings.MaxPlayers(definition.Map.Size)} players.", nameof(definition));

            if (float.IsNaN(definition.StartingMoney) || float.IsInfinity(definition.StartingMoney) ||
                definition.StartingMoney < 0f ||
                definition.HasFeature(BattleFeatures.Economy) && definition.StartingMoney <= 0f)
                throw new ArgumentOutOfRangeException(nameof(definition), "An economy requires positive starting money.");

            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (player.Slot.Id != new PlayerId(i) ||
                    (player.Role == PlayerRole.Human) == player.Slot.IsAi)
                    throw new ArgumentException("Player role must match its slot and controller.", nameof(definition));
                if (definition.Mode == GameMode.BattleSimulation &&
                    player.Role != PlayerRole.SimulationSide)
                    throw new ArgumentException("Simulation requires SimulationSide roles.", nameof(definition));
                if (player.Role == PlayerRole.AiAlly && !IsValidProductionHost(definition, player))
                    throw new ArgumentException("An AI ally must be hosted by a human on its team.", nameof(definition));
            }
        }

        private static bool IsValidProductionHost(BattleDefinition definition, BattlePlayer ally)
        {
            PlayerId host = ally.ProductionHostId;
            if (host.IsNone || host.Index >= definition.Players.Count) return false;
            BattlePlayer hostPlayer = definition.GetPlayer(host);
            return hostPlayer.Role == PlayerRole.Human && hostPlayer.Slot.Team == ally.Slot.Team;
        }
    }
}
