using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Editor.BattleSimulator
{
    public struct SimImpact
    {
        public SimUnit Source;
        public SimUnit Target;
        public int HardPointId;
        public float Damage;
        public DamageType DamageType;
        // Blasts take the ship damage scale whoever fired them.
        public bool FromStrikecraft;
    }
}
