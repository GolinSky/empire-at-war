using EmpireAtWar.Battle.Entities.SpaceStations;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class AutoPowerCombatSnapshot
    {
        private const float CELL_SIZE = 512f;
        private readonly List<IEntity> _units = new List<IEntity>();
        private readonly List<IEntity> _stations = new List<IEntity>();
        private readonly Dictionary<(int X, int Z), List<int>> _cells = new Dictionary<(int, int), List<int>>();
        private readonly List<(IEntity Entity, Vector3 Position)> _nearby = new List<(IEntity, Vector3)>();
        private readonly ForceComposition _own = new ForceComposition();
        private readonly ForceComposition _hostile = new ForceComposition();
        private readonly ForceComposition _engagedHostile = new ForceComposition();
        private readonly IEntityLocator _entities;
        private readonly IPlayerRelations _relations;
        private readonly ShipAbilityService _abilities;
        private readonly UnitCombatProfileCatalog _profiles;
        private readonly ForceCompositionBuilder _forces;
        private readonly AutoPowerTuning _tuning;
        private readonly BattleClock _clock;
        private float _maxTargetFootprint;
        private float _capturedAt = float.NegativeInfinity;

        /// <summary>One snapshot serves every owner: each assessment reads the caster's own owner.</summary>
        public AutoPowerCombatSnapshot(IEntityLocator entities, IPlayerRelations relations, ShipAbilityService abilities,
            UnitCombatProfileCatalog profiles, ForceCompositionBuilder forces, ShipAbilityCatalog catalog, BattleClock clock)
        {
            _entities = entities;
            _relations = relations;
            _abilities = abilities;
            _profiles = profiles;
            _forces = forces;
            _tuning = catalog.AutoPower;
            _clock = clock;
        }

        /// <summary>
        /// Every owner asks once per decision interval; one capture serves them all, so a capture younger than
        /// the interval is kept.
        /// </summary>
        public void CaptureIfStale()
        {
            if (_clock.Elapsed - _capturedAt >= _tuning.DecisionInterval) Capture();
        }

        public void Capture()
        {
            _capturedAt = _clock.Elapsed;
            _units.Clear();
            _stations.Clear();
            _maxTargetFootprint = 0f;
            foreach (List<int> cell in _cells.Values) cell.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                if (entity.Status.IsDestroyed) continue;
                if (entity.IsPlayerBase())
                {
                    _maxTargetFootprint = Mathf.Max(_maxTargetFootprint, ShipAbilityRange.FootprintRadius(entity));
                    _stations.Add(entity);
                }
                else if (entity.TryGetFacade(out IUnitTypeFacade _))
                {
                    _maxTargetFootprint = Mathf.Max(_maxTargetFootprint, ShipAbilityRange.FootprintRadius(entity));
                    Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                    var key = (Mathf.FloorToInt(position.x / CELL_SIZE), Mathf.FloorToInt(position.z / CELL_SIZE));
                    if (!_cells.TryGetValue(key, out List<int> cell))
                    {
                        cell = new List<int>();
                        _cells.Add(key, cell);
                    }
                    cell.Add(_units.Count);
                    _units.Add(entity);
                }
            }
        }

        /// <summary>
        /// Live units, and stations on request, around the caster out to the ability's widest reach; the exact
        /// range is the caller's check. The list is reused by the next collection.
        /// </summary>
        internal List<(IEntity Entity, Vector3 Position)> CollectTargets(IAbilityCasterFacade caster, float range,
            bool includeStations)
        {
            float searchRange = ShipAbilityRange.MaximumDistance(ShipAbilityRange.FootprintRadius(caster.Entity),
                _maxTargetFootprint, range);
            CollectNearby(caster.WorldPosition, searchRange);
            if (includeStations) CollectNearbyStations(caster.WorldPosition, searchRange);
            return _nearby;
        }

        public AutoPowerRole Decide(IAbilityCasterFacade caster, IShipAutoPowerFacade automation,
            AutoPowerShieldLoss shieldLoss) =>
            Assess(caster, automation, shieldLoss, travelling: false, staysHidden: false).Power;

        /// <param name="staysHidden">The owner wants the ship cloaked while hostiles are near (the AI's stealth scout).</param>
        public AutoPowerSituation Assess(IAbilityCasterFacade caster, IShipAutoPowerFacade automation,
            AutoPowerShieldLoss shieldLoss, bool travelling, bool staysHidden)
        {
            _own.Clear();
            _hostile.Clear();
            _engagedHostile.Clear();
            bool canAttack = false;
            bool hostileWarship = false;
            bool hostileShipNearby = false;
            PlayerId owner = caster.Entity.Owner;
            CollectNearby(caster.WorldPosition, caster.RadarRange);
            foreach ((IEntity entity, Vector3 position) in _nearby)
            {
                if (_abilities.IsVisibleHostile(owner, entity))
                {
                    _forces.AddUnit(_hostile, entity);
                    hostileShipNearby |= !entity.Status.ShipClass.IsStrikecraft();
                    if (!automation.CanEngage(entity.Status.ShipClass, position)) continue;
                    _forces.AddUnit(_engagedHostile, entity);
                    hostileWarship |= !entity.Status.ShipClass.IsStrikecraft();
                    canAttack = true;
                }
                else if (_relations.IsAllied(owner, entity.Owner))
                    _forces.AddUnit(_own, entity);
            }
            ShipClass targetClass = caster.Health.ShipClass;
            UnitCombatProfile reference = _profiles.Get(UnitTypeId.Ship(KnownShips.CORELLIAN_CORVETTE));
            float minimumDps = (reference.HullDps(targetClass) + reference.PiercingDps(targetClass)) * _tuning.MinimumCorvetteForce;
            bool meaningful = (hostileWarship || _engagedHostile.UnitCount > 1) &&
                _engagedHostile.HullDps(targetClass) + _engagedHostile.PiercingDps(targetClass) >= minimumDps;
            IHealthModelObserver health = caster.Health;
            bool hasShieldPower = false;
            bool shieldsBoosted = false;
            foreach (ShipAbilitySlot slot in caster.Slots)
            {
                if (slot.Definition.AutoPower != AutoPowerRole.Shields) continue;
                hasShieldPower = true;
                shieldsBoosted |= slot.State == ShipAbilityState.Active;
            }
            AutoPowerRole power = ChooseRole(health.HullPercentage, health.Shields, health.ShieldPercentage,
                hasShieldPower && automation.CanRegenerateShields, shieldsBoosted, shieldLoss, meaningful, canAttack,
                CombatMatchup.Advantage(_hostile, _own), hostileShipNearby);
            bool heavyLoss = shieldLoss == AutoPowerShieldLoss.Heavy;
            // A hostile station alone still counts as nearby, so a station-first ability can open on it.
            bool hostileNearby = !_hostile.IsEmpty || HasHostileStation(owner, caster.WorldPosition, caster.RadarRange);
            return new AutoPowerSituation(power, hostileNearby, engaged: meaningful && canAttack,
                endangered: heavyLoss && health.ShieldPercentage < _tuning.LowShields,
                cornered: IsCornered(health.HullPercentage, automation.MaxShields, shieldLoss), travelling,
                urgent: IsUrgentShieldBoost(health.ShieldPercentage, hasShieldPower && automation.CanRegenerateShields,
                    shieldsBoosted, hostileShipNearby), hostileShip: hostileShipNearby, staysHidden: staysHidden);
        }

        /// <summary>
        /// Hull below <see cref="AutoPowerTuning.LastStandHull"/> after a heavy shield loss. A ship built without
        /// shields has no such burst to wait for: any recent hull loss is enough.
        /// </summary>
        public bool IsCornered(float hull, float maxShields, AutoPowerShieldLoss loss) =>
            hull < _tuning.LastStandHull &&
            (loss == AutoPowerShieldLoss.Heavy || maxShields <= 0f && loss != AutoPowerShieldLoss.None);

        /// <summary>
        /// Shields below <see cref="AutoPowerTuning.ShieldBoostBelow"/> with a visible hostile warship (not
        /// strikecraft) in radar range: boost at once, before any other power choice.
        /// </summary>
        public bool IsUrgentShieldBoost(float shieldFraction, bool canBoostShields, bool shieldsBoosted,
            bool hostileShipNearby) =>
            canBoostShields && !shieldsBoosted && hostileShipNearby && shieldFraction < _tuning.ShieldBoostBelow;

        /// <summary>Priority: urgent Shields (low shields, warship near) → last-stand Weapons → Shields → normal Weapons.</summary>
        /// <remarks>
        /// Any shield damage below the low-shield line asks for Shields: a burst threshold alone can never be met
        /// once fewer shields remain than the burst, and steady fire never reaches it.
        /// Weapons may stack on an active shield boost; heavy loss then no longer holds it back.
        /// </remarks>
        public AutoPowerRole ChooseRole(float hull, float shields, float shieldFraction, bool canBoostShields,
            bool shieldsBoosted, AutoPowerShieldLoss shieldLoss, bool meaningfulForce, bool canAttack,
            float hostileAdvantage, bool hostileShipNearby = false)
        {
            if (IsUrgentShieldBoost(shieldFraction, canBoostShields, shieldsBoosted, hostileShipNearby))
                return AutoPowerRole.Shields;
            if (meaningfulForce && canAttack && hull < _tuning.LastStandHull && shields <= 0f &&
                hostileAdvantage >= _tuning.LastStandForceRatio)
                return AutoPowerRole.Weapons;
            if (canBoostShields && !shieldsBoosted && shieldLoss != AutoPowerShieldLoss.None &&
                shieldFraction < _tuning.LowShields)
                return AutoPowerRole.Shields;
            return meaningfulForce && canAttack && (shieldsBoosted || shieldLoss != AutoPowerShieldLoss.Heavy)
                ? AutoPowerRole.Weapons : AutoPowerRole.None;
        }

        // Cells come from the captured positions; range is checked against the live position.
        private void CollectNearby(Vector3 origin, float range)
        {
            _nearby.Clear();
            int minX = Mathf.FloorToInt((origin.x - range) / CELL_SIZE);
            int maxX = Mathf.FloorToInt((origin.x + range) / CELL_SIZE);
            int minZ = Mathf.FloorToInt((origin.z - range) / CELL_SIZE);
            int maxZ = Mathf.FloorToInt((origin.z + range) / CELL_SIZE);
            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
            {
                if (!_cells.TryGetValue((x, z), out List<int> cell)) continue;
                foreach (int index in cell)
                {
                    IEntity entity = _units[index];
                    if (!IsLive(entity)) continue;
                    Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                    if (PlanarGeometry.Distance(origin, position) <= range) _nearby.Add((entity, position));
                }
            }
        }

        // Stations are few and stay out of the unit grid: force composition rates units only.
        private void CollectNearbyStations(Vector3 origin, float range)
        {
            foreach (IEntity station in _stations)
            {
                if (!IsLive(station)) continue;
                Vector3 position = station.GetFacade<IEntityTransformFacade>().Transform.position;
                if (PlanarGeometry.Distance(origin, position) <= range) _nearby.Add((station, position));
            }
        }

        private bool HasHostileStation(PlayerId owner, Vector3 origin, float range)
        {
            foreach (IEntity station in _stations)
                if (IsLive(station) && _abilities.IsVisibleHostile(owner, station) &&
                    PlanarGeometry.Distance(origin, station.GetFacade<IEntityTransformFacade>().Transform.position) <= range)
                    return true;
            return false;
        }

        internal bool IsLive(IEntity entity) =>
            _entities.TryGetEntity(entity.Id, out IEntity registered) && ReferenceEquals(entity, registered) &&
            !entity.Status.IsDestroyed;
    }
}
