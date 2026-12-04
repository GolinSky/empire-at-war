using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Ui.Base
{
    /// <summary>The one place unit class and role names become player-facing text (sentence case).</summary>
    public static class UnitLabels
    {
        public static string Of(ShipClass shipClass) => shipClass switch
        {
            ShipClass.Fighter => "Fighter",
            ShipClass.Bomber => "Bomber",
            ShipClass.Interceptor => "Interceptor",
            ShipClass.HeroStrikecraft => "Hero strikecraft",
            ShipClass.Corvette => "Corvette",
            ShipClass.Frigate => "Frigate",
            ShipClass.Cruiser => "Cruiser",
            ShipClass.HeavyCruiser => "Heavy cruiser",
            ShipClass.Capital => "Capital",
            ShipClass.BattleCruiser => "Battlecruiser",
            ShipClass.Dreadnought => "Dreadnought",
            ShipClass.Structure => "Structure",
            _ => throw new System.ArgumentOutOfRangeException(nameof(shipClass), shipClass, null)
        };

        /// <summary>One role flag; other flags read as their enum name.</summary>
        public static string Of(UnitRole role) => role switch
        {
            UnitRole.Dps => "DPS",
            UnitRole.MissileSpecialist => "Missile specialist",
            UnitRole.IonSpecialist => "Ion specialist",
            UnitRole.AntiStrikecraft => "Anti-strikecraft",
            UnitRole.AntiCapital => "Anti-capital",
            _ => role.ToString()
        };
    }
}
