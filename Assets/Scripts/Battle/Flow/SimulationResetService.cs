using System.Collections.Generic;
using System.Threading;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class SimulationResetService
    {
        private readonly IPlayerScopes _players;
        private readonly PlayerRoster _roster;
        private readonly ShotPoolPrewarmer _shots;
        private readonly BoltFlightBatch _bolts;
        private readonly IncomingMissileRegistry _missiles;
        private readonly UnitWreckService _wrecks;
        private readonly UnitExplosionService _explosions;
        private readonly FighterExplosionPool _fighters;
        private readonly HardPointExplosionPool _hardPoints;
        private readonly HullScorchBlastPool _scorchBlasts;
        private readonly MuzzleBlastPool _muzzleBlasts;
        private readonly ImpactVfx _impacts;
        private readonly BattleOutcomeService _victory;
        private readonly IReadOnlyList<IBattleResettable> _resettables;
        private readonly ShipAbilityService _abilities;
        private readonly HarmonicBombService _bombs;
        private readonly RepairService _repairs;
        private readonly CombatAttackCoordinator _attacks;
        private readonly BattleDefinition _battle;

        public SimulationResetService(IPlayerScopes players, PlayerRoster roster, ShotPoolPrewarmer shots,
            BoltFlightBatch bolts, IncomingMissileRegistry missiles, UnitWreckService wrecks,
            UnitExplosionService explosions, FighterExplosionPool fighters, HardPointExplosionPool hardPoints,
            HullScorchBlastPool scorchBlasts, MuzzleBlastPool muzzleBlasts, ImpactVfx impacts, BattleOutcomeService victory,
            IReadOnlyList<IBattleResettable> resettables, ShipAbilityService abilities,
            CombatAttackCoordinator attacks, HarmonicBombService bombs, RepairService repairs, BattleDefinition battle)
        {
            _battle = battle;
            _players = players; _roster = roster; _shots = shots; _bolts = bolts;
            _missiles = missiles; _wrecks = wrecks; _explosions = explosions; _fighters = fighters;
            _hardPoints = hardPoints; _scorchBlasts = scorchBlasts; _muzzleBlasts = muzzleBlasts; _impacts = impacts; _victory = victory;
            _resettables = resettables; _abilities = abilities; _attacks = attacks;
            _bombs = bombs;
            _repairs = repairs;
        }

        public async Awaitable ResetAsync(SimulationSetup setup, CancellationToken cancellationToken)
        {
            _abilities.Clear();
            _bombs.Clear();
            _repairs.Clear();
            _players.DisposeAll();
            _attacks.ClearPendingAttacks();
            // Today the team intel (cleared at this point before W5-f) and the team AI pictures.
            for (int i = 0; i < _resettables.Count; i++) _resettables[i].ResetForSimulation();
            _shots.Clear(); _bolts.Clear(); _missiles.Clear();
            _wrecks.Clear(); _explosions.Clear(); _fighters.Clear(); _hardPoints.Clear(); _scorchBlasts.Clear(); _muzzleBlasts.Clear(); _impacts.Clear();
            await Awaitable.NextFrameAsync(cancellationToken);
            _roster.Replace(SimulationPreset.Create(setup, _battle.Map.Planet).Build().Slots);
            _players.Rebuild();
            _victory.Reset();
        }
    }
}
