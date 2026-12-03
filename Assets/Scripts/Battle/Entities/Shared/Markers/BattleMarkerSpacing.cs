namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Screen spacing of battle markers at a camera zoom: cell pitch and squadron cluster join/leave distances.</summary>
    public static class BattleMarkerSpacing
    {
        private const float CELL_PITCH = 72f;
        private const float JOIN_PITCHES = 1.25f;
        private const float LEAVE_PITCHES = 3f;

        public static float Pitch(float zoom) => CELL_PITCH * zoom;
        public static float JoinPixels(float zoom) => JOIN_PITCHES * Pitch(zoom);
        public static float LeavePixels(float zoom) => LEAVE_PITCHES * Pitch(zoom);
    }
}
