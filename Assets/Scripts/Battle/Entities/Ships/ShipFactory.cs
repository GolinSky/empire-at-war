using System;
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
        private readonly ShipsData _shipsData;
        private readonly ILocalPlayer _localPlayer;
        private readonly IUniqueIdGenerator _ids;
        private readonly FactionCatalog _factions;
        private readonly IPlayerRoster _players;

        public ShipFactory(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership, ShipsData shipsData,
            ILocalPlayer localPlayer, IUniqueIdGenerator ids, FactionCatalog factions, IPlayerRoster players)
            : base(assets, scope, ownership)
        {
            _shipsData = shipsData;
            _localPlayer = localPlayer;
            _ids = ids;
            _factions = factions;
            _players = players;
        }

        public virtual IEntity Create(PlayerId owner, ShipType shipType, Vector3 position) =>
            Create(owner, shipType, position, _ids.GenerateUniqueId(), ShipSpawnPose.Hyperspace);

        /// <summary>Jumps a ship in with a chosen heading: the player's, or the AI landing's.</summary>
        public virtual IEntity Create(PlayerId owner, ShipType shipType, Vector3 position, Quaternion rotation) =>
            Create(owner, shipType, position, _ids.GenerateUniqueId(), ShipSpawnPose.HyperspaceFacing(rotation));

        /// <summary>Creates a ship with a known id; a restored pose places it without a hyperspace jump.</summary>
        public IEntity Create(PlayerId owner, ShipType shipType, Vector3 position, long entityId, ShipSpawnPose pose)
        {
            ShipData data = Assets.Load<ShipData>(_shipsData.GetShipDataPath(shipType));
            FactionType shipFaction = _factions.GetShipFaction(shipType, _players.Get(owner).Faction);
            return SpawnEntity(Assets.LoadComponent<Ship>(ShipAssets.GetViewKey(shipType)), position, Quaternion.identity,
                (builder, view) => new ShipInstaller(view, data, _localPlayer, owner, entityId, position, shipType, pose,
                    shipFaction).Install(builder));
        }
    }
}
