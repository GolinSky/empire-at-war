using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using UnityEngine;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    public class MiningFacilityFactory : EntityScopeSpawner
    {
        private readonly ILocalPlayer _localPlayer;
        private readonly IUniqueIdGenerator _ids;
        private readonly MiningFacilityCatalog _catalog;
        private readonly IPlayerRoster _roster;
        private readonly IReadOnlyList<ICaptureSiteDirectory> _sites;
        private readonly IGameModelObserver _game;

        public MiningFacilityFactory(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership, ILocalPlayer localPlayer,
            IUniqueIdGenerator ids, MiningFacilityCatalog catalog, IPlayerRoster roster,
            IReadOnlyList<ICaptureSiteDirectory> sites, IGameModelObserver game) : base(assets, scope, ownership)
        {
            _localPlayer = localPlayer;
            _ids = ids;
            _catalog = catalog;
            _roster = roster;
            _sites = sites;
            _game = game;
        }

        public virtual IEntity Create(PlayerId owner, MiningFacilityType type, Vector3 position, float? buildDuration = null) =>
            Create(owner, type, position, _ids.GenerateUniqueId(), buildDuration);

        /// <summary>Creates a facility with a known id, e.g. one restored from a save.</summary>
        public IEntity Create(PlayerId owner, MiningFacilityType type, Vector3 position, long entityId, float? buildDuration = null)
        {
            MiningFacilityDefinition definition = _catalog.GetDefinition(type);
            MiningFacilityData data = Assets.Load<MiningFacilityData>(definition.DataAddress);
            // A facility without a purchase row is built by a capture site, which holds its build time.
            float buildTime = buildDuration ?? (_catalog.TryGetPurchase(type, out FactionData purchase)
                ? purchase.BuildTime
                : Assets.Load<CaptureSiteData>(nameof(CaptureSiteData)).GetFacilityCost(type).BuildTime);
            float income = GetIncome(owner, definition, data);
            return SpawnEntity(Assets.LoadComponent<MiningFacility>(definition.ViewAddress), position, Quaternion.identity,
                (builder, view) => new MiningFacilityInstaller(view, data,
                    _localPlayer, owner, entityId, position, definition, income, buildTime).Install(builder));
        }

        /// <summary>
        /// A mine on a capture site pays its share of the map's <see cref="MiningPool"/>, so income per player is the
        /// same on every map size and player count; in Survival the defenders' team shares the ring's pool. Station
        /// miners, and mines on a map without mining spots, pay the income of their data.
        /// </summary>
        private float GetIncome(PlayerId owner, MiningFacilityDefinition definition, MiningFacilityData data)
        {
            if (!definition.PaysPoolShare) return data.Income;
            int spots = 0;
            foreach (ICaptureSiteDirectory directory in _sites)
                foreach (ICaptureSite site in directory.Sites)
                    if (site.Kind == CaptureSiteKind.Mining) spots++;
            if (spots == 0) return data.Income;
            if (_game.GameMode != GameMode.Survival) return MiningPool.GetSpotIncome(_roster.Players.Count, spots);
            int defenders = 0;
            foreach (PlayerSlot player in _roster.Players)
                if (player.Id == owner || _roster.IsAllied(owner, player.Id)) defenders++;
            return MiningPool.GetSurvivalSpotIncome(defenders, spots);
        }
    }
}
