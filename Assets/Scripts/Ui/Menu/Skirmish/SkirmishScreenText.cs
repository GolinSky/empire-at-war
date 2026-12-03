using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    /// <summary>
    /// Skirmish setup screen text and row rules read from the model; the view writes them to its widgets.
    /// </summary>
    internal static class SkirmishScreenText
    {
        private const string HUMAN_OCCUPANT_LABEL = "Human";
        private const string KICK_OPTION_LABEL = "Kick";
        private const string FORCE_START_LABEL = "FORCE START";
        private const string READY_LABEL = "READY";
        private const string CANCEL_READY_LABEL = "NOT READY";
        // Online AI rows list the open seat after the AI levels.
        internal const int VACANT_OPTION_INDEX = 5;

        // Labels for the AI rows, in SkirmishSlotOccupant order (Closed .. AiUltraHard).
        private static readonly string[] AI_OCCUPANT_OPTIONS =
        {
            "Closed", "AI Easy", "AI Medium", "AI Hard", "AI Ultra Hard"
        };
        private static readonly string[] ONLINE_AI_OCCUPANT_OPTIONS =
        {
            "Closed", "AI Easy", "AI Medium", "AI Hard", "AI Ultra Hard", "Open"
        };

        // A match needs at least two opposing teams among the open rows.
        public static bool IsReady(ISkirmishModelObserver model) =>
            model.CanStart && (!model.IsOnline || model.AllHumansReady);

        public static string ActiveSlots(ISkirmishModelObserver model, int capacity) =>
            $"{model.ActivePlayerCount} / {capacity} SLOTS ACTIVE";

        public static string Readiness(ISkirmishModelObserver model, int capacity)
        {
            bool overCapacity = model.ActivePlayerCount > capacity;
            return overCapacity ? "LARGER MAP REQUIRED"
                : !model.CanStart ? "OPPOSING TEAM REQUIRED"
                : !model.IsOnline ? "READY TO DEPLOY"
                : model.AllHumansReady ? "ALL COMMANDERS READY"
                : $"{model.ReadyHumanCount} / {model.HumanCount} COMMANDERS READY";
        }

        public static string MatchSummary(ISkirmishModelObserver model, int capacity, string lobbyStatus)
        {
            bool overCapacity = model.ActivePlayerCount > capacity;
            return overCapacity ? $"{model.MapSize} supports {capacity} players. Choose a larger map or close slots."
                : model.IsOnline && lobbyStatus.Length > 0 ? lobbyStatus
                : model.CanStart
                    ? $"{model.ActivePlayerCount} players   /   {model.ActiveTeamCount} opposing teams   /   ${model.StartingMoney:N0} per player"
                    : "Enable at least two opposing teams to start.";
        }

        // Offline and host: start (forced while a member is not ready). Lobby client: toggles its ready tick.
        public static string StartLabel(ISkirmishModelObserver model, string offlineStartLabel)
        {
            bool isClient = model.IsOnline && !model.IsHost;
            return isClient ? model.IsLocalReady ? CANCEL_READY_LABEL : READY_LABEL
                : model.IsOnline && !model.AllHumansReady ? FORCE_START_LABEL
                : offlineStartLabel;
        }

        public static SkirmishSlotRowState CreateRowState(ISkirmishModelObserver model, int slotIndex, Texture2D avatar)
        {
            SkirmishSlotSetup slot = model.Slots[slotIndex];
            bool occupantEditable = model.CanEditOccupant(slotIndex);
            bool detailsEditable = model.CanEditDetails(slotIndex);
            bool teamEditable = model.CanEditTeam(slotIndex);
            if (slot.IsHuman)
            {
                string name = model.IsOnline ? slot.PlayerName : HUMAN_OCCUPANT_LABEL;
                string title = !model.IsOnline ? "COMMANDER" : slot.Ready ? "READY" : "NOT READY";
                // Online the name sits under the avatar; offline the role label keeps YOU.
                string role = model.IsOnline ? slot.PlayerName : "YOU";
                string[] options = occupantEditable ? new[] { name, KICK_OPTION_LABEL } : new[] { name };
                return new SkirmishSlotRowState(title, role, options, 0,
                    occupantEditable, detailsEditable, teamEditable, avatar);
            }

            bool isVacant = slot.Occupant == SkirmishSlotOccupant.Vacant;
            return new SkirmishSlotRowState(
                isVacant ? "OPEN SEAT   /   WAITING FOR A PLAYER" : $"PLAYER {slotIndex + 1}",
                isVacant ? "OPEN" : slot.IsOpen ? "AI" : "OFF",
                model.IsOnline ? ONLINE_AI_OCCUPANT_OPTIONS : AI_OCCUPANT_OPTIONS,
                isVacant ? VACANT_OPTION_INDEX : (int)slot.Occupant,
                occupantEditable, detailsEditable, teamEditable, null);
        }
    }
}
