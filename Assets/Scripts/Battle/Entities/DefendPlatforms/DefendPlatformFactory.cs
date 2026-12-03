using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Services.VContainer;
using EmpireAtWar.Services.Factory;
using UnityEngine;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities.DefendPlatforms
{
    public class DefendPlatformFactory : BaseFactory
    {
        private readonly ILocalPlayer _localPlayer;
        private readonly IUniqueIdGenerator _ids;
        private readonly DefendPlatformCatalog _catalog;

        public DefendPlatformFactory(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership, ILocalPlayer localPlayer,
            IUniqueIdGenerator ids, DefendPlatformCatalog catalog) : base(assets, scope, ownership)
        {
            _localPlayer = localPlayer;
            _ids = ids;
            _catalog = catalog;
        }

        public virtual DefendPlatform Create(PlayerId owner, DefendPlatformType type, Vector3 position, float? buildDuration = null) =>
            Create(owner, type, position, _ids.GenerateUniqueId(), buildDuration);

        /// <summary>Creates a platform at a player-chosen heading, e.g. a placed reinforcement.</summary>
        public DefendPlatform Create(PlayerId owner, DefendPlatformType type, Vector3 position, Quaternion rotation) =>
            Create(owner, type, position, rotation, _ids.GenerateUniqueId(), null);

        /// <summary>Creates a platform with a known id, e.g. one restored from a save.</summary>
        public DefendPlatform Create(PlayerId owner, DefendPlatformType type, Vector3 position, long entityId, float? buildDuration = null) =>
            Create(owner, type, position, Quaternion.identity, entityId, buildDuration);

        /// <summary>Creates a platform with a known id and heading, e.g. one restored from a save or the host.</summary>
        public DefendPlatform Create(PlayerId owner, DefendPlatformType type, Vector3 position, Quaternion rotation,
            long entityId, float? buildDuration)
        {
            DefendPlatformData data = Assets.Load<DefendPlatformData>(DefendPlatformAssets.GetDataName(type));
            float buildTime = buildDuration ?? (type == DefendPlatformType.BattleAsteroid
                ? Assets.Load<CaptureSiteData>(nameof(CaptureSiteData)).GetCost(SiteFacilityType.BattleAsteroid).BuildTime
                : _catalog.Get(type).BuildTime);
            return Spawn(Assets.LoadComponent<DefendPlatform>(DefendPlatformAssets.GetViewName(type)), position, rotation,
                (builder, view) => new DefendPlatformInstaller(view, data, _localPlayer, owner, entityId, position, type, buildTime).Install(builder));
        }
    }
}
