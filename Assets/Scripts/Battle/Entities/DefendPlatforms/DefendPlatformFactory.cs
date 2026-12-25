using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Platform.Assets;
using UnityEngine;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities.DefendPlatforms
{
    public class DefendPlatformFactory : EntityScopeSpawner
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

        public virtual IEntity Create(PlayerId owner, DefendPlatformType type, Vector3 position, float? buildDuration = null) =>
            Create(owner, type, position, _ids.GenerateUniqueId(), buildDuration);

        /// <summary>Creates a platform at a player-chosen heading, e.g. a placed reinforcement.</summary>
        public IEntity Create(PlayerId owner, DefendPlatformType type, Vector3 position, Quaternion rotation) =>
            Create(owner, type, position, rotation, _ids.GenerateUniqueId(), null);

        /// <summary>Creates a platform with a known id, e.g. one restored from a save.</summary>
        public IEntity Create(PlayerId owner, DefendPlatformType type, Vector3 position, long entityId, float? buildDuration = null) =>
            Create(owner, type, position, Quaternion.identity, entityId, buildDuration);

        /// <summary>Creates a platform with a known id and heading, e.g. one restored from a save or the host.</summary>
        public IEntity Create(PlayerId owner, DefendPlatformType type, Vector3 position, Quaternion rotation,
            long entityId, float? buildDuration)
        {
            DefendPlatformDefinition definition = _catalog.GetDefinition(type);
            DefendPlatformData data = Assets.Load<DefendPlatformData>(definition.DataAddress);
            // A platform without a purchase row is built by a capture site, which holds its build time.
            float buildTime = buildDuration ?? (_catalog.TryGetPurchase(type, out FactionData purchase)
                ? purchase.BuildTime
                : Assets.Load<CaptureSiteData>(nameof(CaptureSiteData)).GetPlatformCost(type).BuildTime);
            return SpawnEntity(Assets.LoadComponent<DefendPlatform>(definition.ViewAddress), position, rotation,
                (builder, view) => new DefendPlatformInstaller(view, data, _localPlayer, owner, entityId, position, definition, buildTime).Install(builder));
        }
    }
}
