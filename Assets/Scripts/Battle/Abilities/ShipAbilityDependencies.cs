using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class ShipAbilityDependencies
    {
        public IEntityLocator Entities { get; }
        public IPlayerRelations Relations { get; }
        public ImpactEffects ImpactPresenter { get; }
        public WeaponsData WeaponsData { get; }
        public HarmonicBombService HarmonicBombs { get; }
        public IVisionService Vision { get; }
        public IMatchSession Session { get; }
        public IBattleAreaWriter BattleAreas { get; }
        public GravityWellEffects GravityWells { get; }
        /// <summary>Relays, for auto-use rules that read who holds them (Interdict).</summary>
        public IReinforcementZoneSource Zones { get; }
        /// <summary>Reused beam, shot and wave visuals.</summary>
        public AbilityEffectPool Effects { get; }

        public ShipAbilityDependencies(IEntityLocator entities, IPlayerRelations relations,
            ImpactEffects impactPresenter, WeaponsData weaponsData, HarmonicBombService harmonicBombs, IVisionService vision, IMatchSession session,
            IBattleAreaWriter battleAreas, GravityWellEffects gravityWells, IReinforcementZoneSource zones,
            AbilityEffectPool effects)
        {
            Effects = effects;
            Entities = entities;
            Relations = relations;
            ImpactPresenter = impactPresenter;
            WeaponsData = weaponsData;
            HarmonicBombs = harmonicBombs;
            Vision = vision;
            Session = session;
            BattleAreas = battleAreas;
            GravityWells = gravityWells;
            Zones = zones;
        }
    }
}
