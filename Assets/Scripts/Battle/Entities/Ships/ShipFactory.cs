using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Platform.Assets;
using UnityEngine;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public class ShipFactory : EntityScopeSpawner
    {
        private readonly UnitCatalog _units;
        private readonly ILocalPlayer _localPlayer;
        private readonly IUniqueIdGenerator _ids;
        private readonly FactionCatalog _factions;
        private readonly IPlayerRoster _players;
        private readonly ShipAbilityCatalog _abilities;

        public ShipFactory(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership, UnitCatalog units,
            ILocalPlayer localPlayer, IUniqueIdGenerator ids, FactionCatalog factions, IPlayerRoster players,
            ShipAbilityCatalog abilities)
            : base(assets, scope, ownership)
        {
            _units = units;
            _localPlayer = localPlayer;
            _ids = ids;
            _factions = factions;
            _players = players;
            _abilities = abilities;
        }

        public virtual IEntity Create(PlayerId owner, ShipType shipType, Vector3 position) =>
            Create(owner, shipType, position, _ids.GenerateUniqueId(), ShipSpawnPose.Hyperspace);

        /// <summary>Jumps a ship in with a chosen heading: the player's, or the AI landing's.</summary>
        public virtual IEntity Create(PlayerId owner, ShipType shipType, Vector3 position, Quaternion rotation) =>
            Create(owner, shipType, position, _ids.GenerateUniqueId(), ShipSpawnPose.HyperspaceFacing(rotation));

        /// <summary>Creates a ship with a known id; a restored pose places it without a hyperspace jump.</summary>
        public IEntity Create(PlayerId owner, ShipType shipType, Vector3 position, long entityId, ShipSpawnPose pose)
        {
            ShipDefinition definition = _units.GetShip(shipType);
            ShipData data = Assets.Load<ShipData>(definition.Data.AssetGUID);
            FactionType shipFaction = _factions.GetShipFaction(shipType, _players.Get(owner).Faction);
            return SpawnEntity(Assets.LoadComponent<Ship>(definition.View.AssetGUID), position, Quaternion.identity,
                (builder, view) => new ShipInstaller(view, data, _localPlayer, owner, entityId, position, shipType, pose,
                    shipFaction, _abilities.GetUnitParts(data.Abilities)).Install(builder));
        }
    }
}
