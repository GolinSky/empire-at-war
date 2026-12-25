using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Platform.Assets;
using UnityEngine;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public class SquadronFactory : EntityScopeSpawner
    {
        private readonly UnitCatalog _units;
        private readonly ILocalPlayer _localPlayer;
        private readonly IUniqueIdGenerator _ids;
        private readonly FighterPoseBatch _poses;
        private readonly FactionCatalog _factions;
        private readonly IPlayerRoster _players;
        private readonly ShipAbilityCatalog _abilities;

        public SquadronFactory(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership, UnitCatalog units,
            ILocalPlayer localPlayer, IUniqueIdGenerator ids, FighterPoseBatch poses, FactionCatalog factions,
            IPlayerRoster players,
            ShipAbilityCatalog abilities)
            : base(assets, scope, ownership)
        {
            _units = units;
            _localPlayer = localPlayer;
            _ids = ids;
            _poses = poses;
            _factions = factions;
            _players = players;
            _abilities = abilities;
        }

        public virtual Squadron Create(PlayerId owner, SquadronType squadronType, Vector3 position, Quaternion rotation) =>
            Create(owner, squadronType, position, rotation, _ids.GenerateUniqueId());

        /// <summary>Creates a squadron with a known id, e.g. one restored from a save.</summary>
        public Squadron Create(PlayerId owner, SquadronType squadronType, Vector3 position, Quaternion rotation,
            long entityId)
        {
            _poses.CompletePlacement();
            SquadronDefinition definition = _units.GetSquadron(squadronType);
            SquadronData data = Assets.Load<SquadronData>(definition.Data.AssetGUID);
            FactionType squadronFaction = _factions.GetSquadronFaction(squadronType, _players.Get(owner).Faction);
            return Spawn(Assets.LoadComponent<Squadron>(definition.View.AssetGUID), position, rotation,
                (builder, view) => new SquadronInstaller(view, data, _localPlayer, owner, entityId, position,
                    squadronType, rotation, squadronFaction, _abilities.GetUnitParts(data.Abilities)).Install(builder));
        }
    }
}
