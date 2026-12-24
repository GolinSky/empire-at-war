using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Every ship and squadron kind in the game, retired ones included (old saves still name them).</summary>
    [CreateAssetMenu(fileName = nameof(UnitCatalog), menuName = "Data/Units/Unit Catalog")]
    public sealed class UnitCatalog : Data
    {
        [SerializeField] private ShipDefinition[] ships = Array.Empty<ShipDefinition>();
        [SerializeField] private SquadronDefinition[] squadrons = Array.Empty<SquadronDefinition>();

        private Dictionary<int, ShipDefinition> _shipsById;
        private Dictionary<int, SquadronDefinition> _squadronsById;
        private Dictionary<string, UnitDefinition> _unitsByKey;

        public IReadOnlyList<ShipDefinition> Ships => ships;
        public IReadOnlyList<SquadronDefinition> Squadrons => squadrons;

        private void OnValidate()
        {
            _unitsByKey = null;
        }

        public UnitDefinition Get(UnitTypeId id) =>
            TryGet(id, out UnitDefinition definition)
                ? definition
                : throw new KeyNotFoundException($"No unit definition for {(id.IsShip ? "ship" : "squadron")} id {id.Id}.");

        /// <summary>False for an id no unit has, such as one read from a damaged save.</summary>
        public bool TryGet(UnitTypeId id, out UnitDefinition definition)
        {
            if (id.IsShip)
            {
                bool isKnownShip = TryGetShip(id.Id, out ShipDefinition ship);
                definition = ship;
                return isKnownShip;
            }

            bool isKnownSquadron = TryGetSquadron(id.Id, out SquadronDefinition squadron);
            definition = squadron;
            return isKnownSquadron;
        }

        public bool TryGetShip(int id, out ShipDefinition definition)
        {
            BuildLookups();
            return _shipsById.TryGetValue(id, out definition);
        }

        public bool TryGetSquadron(int id, out SquadronDefinition definition)
        {
            BuildLookups();
            return _squadronsById.TryGetValue(id, out definition);
        }

        public bool TryGetByKey(string key, out UnitDefinition definition)
        {
            BuildLookups();
            return _unitsByKey.TryGetValue(key, out definition);
        }

        // Keys are unique over ships and squadrons, ids only inside one category; a duplicate throws here.
        private void BuildLookups()
        {
            if (_unitsByKey != null)
            {
                return;
            }

            Dictionary<string, UnitDefinition> unitsByKey = new Dictionary<string, UnitDefinition>();
            _shipsById = new Dictionary<int, ShipDefinition>();
            _squadronsById = new Dictionary<int, SquadronDefinition>();
            foreach (ShipDefinition ship in ships)
            {
                _shipsById.Add(ship.Id, ship);
                unitsByKey.Add(ship.Key, ship);
            }
            foreach (SquadronDefinition squadron in squadrons)
            {
                _squadronsById.Add(squadron.Id, squadron);
                unitsByKey.Add(squadron.Key, squadron);
            }
            _unitsByKey = unitsByKey;
        }
    }
}
