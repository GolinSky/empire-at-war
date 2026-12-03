namespace EmpireAtWar.Battle.Entities
{
    public interface IUnitRenderStateComponent
    {
        uint WreckUserValue { get; }

        void SetHighlight(UnitHighlight flags);

        void SetHullDamage(float hullPercentage);

        void SetIonStunned(bool stunned);
    }
}
