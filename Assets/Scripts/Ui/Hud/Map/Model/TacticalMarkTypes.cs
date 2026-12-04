using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Ui.Hud.Map
{
    /// <summary>The one map between tactical marker types and their minimap mark types.</summary>
    public static class TacticalMarkTypes
    {
        public static MarkType ToMarkType(TacticalMarkerType type) => type switch
        {
            TacticalMarkerType.Look => MarkType.TacticalLook,
            TacticalMarkerType.Attack => MarkType.TacticalAttack,
            TacticalMarkerType.Capture => MarkType.TacticalCapture,
            TacticalMarkerType.Defend => MarkType.TacticalDefend,
            TacticalMarkerType.Rally => MarkType.TacticalRally,
            TacticalMarkerType.Retreat => MarkType.TacticalRetreat,
            _ => throw new System.ArgumentOutOfRangeException(nameof(type), type, null)
        };

        public static bool TryGetTacticalType(MarkType markType, out TacticalMarkerType type)
        {
            switch (markType)
            {
                case MarkType.TacticalLook: type = TacticalMarkerType.Look; return true;
                case MarkType.TacticalAttack: type = TacticalMarkerType.Attack; return true;
                case MarkType.TacticalCapture: type = TacticalMarkerType.Capture; return true;
                case MarkType.TacticalDefend: type = TacticalMarkerType.Defend; return true;
                case MarkType.TacticalRally: type = TacticalMarkerType.Rally; return true;
                case MarkType.TacticalRetreat: type = TacticalMarkerType.Retreat; return true;
                default: type = default; return false;
            }
        }

        public static bool IsTactical(MarkType markType) => TryGetTacticalType(markType, out _);
    }
}
