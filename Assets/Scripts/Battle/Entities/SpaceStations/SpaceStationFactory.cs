using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Platform.Assets;
using UnityEngine;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public class SpaceStationFactory : EntityScopeSpawner
    {
        private readonly ILocalPlayer _localPlayer;
        private readonly IUniqueIdGenerator _ids;
        private readonly SecondStationLevelModel _secondStationLevel;
        private readonly FactionCatalog _factions;

        public SpaceStationFactory(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership, ILocalPlayer localPlayer,
            IUniqueIdGenerator ids, SecondStationLevelModel secondStationLevel, FactionCatalog factions)
            : base(assets, scope, ownership)
        {
            _localPlayer = localPlayer;
            _ids = ids;
            _secondStationLevel = secondStationLevel;
            _factions = factions;
        }

        public virtual IEntity Create(PlayerId owner, FactionType factionType, Vector3 position) =>
            Create(owner, factionType, position, _ids.GenerateUniqueId());

        /// <summary>Creates a station with a known id, e.g. one restored from a save.</summary>
        public IEntity Create(PlayerId owner, FactionType factionType, Vector3 position, long entityId) =>
            Create(owner, factionType, position, entityId, null);

        /// <summary>A bought second station; it uses the owner's second-station level.</summary>
        public IEntity CreateSecond(PlayerId owner, FactionType factionType, Vector3 position)
        {
            _secondStationLevel.ResetForNewStation();
            return CreateSecond(owner, factionType, position, _ids.GenerateUniqueId());
        }

        public IEntity CreateSecond(PlayerId owner, FactionType factionType, Vector3 position, long entityId) =>
            Create(owner, factionType, position, entityId, _secondStationLevel);

        private IEntity Create(PlayerId owner, FactionType factionType, Vector3 position, long entityId,
            SecondStationLevelModel secondStationLevel)
        {
            SpaceStationData data = Assets.Load<SpaceStationData>(nameof(SpaceStationData));
            return SpawnEntity(Assets.LoadComponent<SpaceStation>(SpaceStationAssets.GetViewKey(_factions.Get(factionType))), position, Quaternion.identity,
                (builder, view) => new SpaceStationInstaller(view, data, _localPlayer,
                    owner, entityId, position, factionType, secondStationLevel).Install(builder));
        }
    }
}
