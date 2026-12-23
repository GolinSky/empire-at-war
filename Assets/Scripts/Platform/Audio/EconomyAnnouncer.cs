using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Platform.Audio
{
    /// <summary>Announces the local faction's purchases, research, production, station upgrades, deployments and unit cap.</summary>
    public sealed class EconomyAnnouncer : IInitializable, ILateDisposable
    {
        private const float EVENT_COOLDOWN = AnnouncementCooldowns.EVENT;
        private const float CONSTRUCTION_COOLDOWN = AnnouncementCooldowns.CONSTRUCTION;
        private const float CAP_COOLDOWN = 3f;
        private readonly FactionAnnouncer _announcer;
        private readonly ShipSfxData _ships;
        private readonly ProductionService _faction;
        private readonly ProductionModel _model;
        private readonly FactionRoster _roster;
        private readonly ReinforcementDeployment _reinforcements;
        private readonly ReinforcementModel _capacity;
        private bool _capReached;

        public EconomyAnnouncer(FactionAnnouncer announcer, ShipSfxData ships, ProductionService faction,
            ProductionModel model, FactionRoster roster, ReinforcementDeployment reinforcements,
            ReinforcementModel capacity)
        {
            _announcer = announcer;
            _ships = ships;
            _faction = faction;
            _model = model;
            _roster = roster;
            _reinforcements = reinforcements;
            _capacity = capacity;
        }

        public void Initialize()
        {
            _capReached = _capacity.CurrentUnitCapacity >= _capacity.MaxUnitCapacity;
            _faction.PurchaseAccepted += HandlePurchaseAccepted;
            _faction.PurchaseCanceled += HandlePurchaseCanceled;
            _faction.StationUpgraded += HandleStationUpgraded;
            _faction.ResearchCompleted += HandleResearchCompleted;
            _faction.UnitProduced += HandleUnitProduced;
            _reinforcements.ReinforcementDeployed += HandleDeployed;
            _reinforcements.CapacityRejected += HandleCapacityRejected;
            _capacity.OnCapacityChanged += HandleCapacityChanged;
        }

        private void HandlePurchaseAccepted(UnitRequest request)
        {
            FactionAnnouncerSet clips = _announcer.Clips;
            if (request is ResearchUnitRequest) _announcer.Announce(clips.UpgradeProgress, AnnouncementPriority.Progress);
            else if (request is LevelUnitRequest or SecondStationLevelUnitRequest) _announcer.Announce(clips.TechUpgradeProgress, AnnouncementPriority.Progress);
            else if (request is ShipUnitRequest || request is SquadronUnitRequest)
                _announcer.Announce(clips.UnitProduction, AnnouncementPriority.Progress);
        }

        private void HandlePurchaseCanceled(UnitRequest request)
        {
            FactionAnnouncerSet clips = _announcer.Clips;
            if (request is ResearchUnitRequest) _announcer.Announce(clips.UpgradeCanceled, AnnouncementPriority.Progress);
            else if (request is LevelUnitRequest or SecondStationLevelUnitRequest) _announcer.Announce(clips.TechUpgradeCanceled, AnnouncementPriority.Progress);
        }

        private void HandleResearchCompleted(ResearchType type) =>
            _announcer.Announce(_announcer.Clips.UpgradeComplete, AnnouncementPriority.Notification);

        private void HandleUnitProduced(UnitRequest request)
        {
            AudioClip clip;
            switch (request)
            {
                case ShipUnitRequest ship: clip = _ships.GetUnit(ship.Key).Ready; break;
                case SquadronUnitRequest squadron: clip = _ships.GetUnit(squadron.Key).Ready; break;
                default: return;
            }
            _announcer.Announce(clip != null ? clip : _announcer.Clips.ConstructionComplete, AnnouncementPriority.Progress,
                clip != null ? EVENT_COOLDOWN : CONSTRUCTION_COOLDOWN);
        }

        private void HandleStationUpgraded() => AnnounceStationUpgrade(_model.CurrentLevel);

        /// <summary>Station-upgrade line, followed by "new construction" when <paramref name="level"/> unlocks a unit or structure.</summary>
        public void AnnounceStationUpgrade(int level)
        {
            if (_announcer.IsEnded) return;
            _announcer.AnnounceStationUpgrade(HasNewConstruction(level) ? _announcer.Clips.NewConstruction : null);
        }

        private bool HasNewConstruction(int level)
        {
            foreach (var ship in _roster.Ships) if (ship.Value.AvailableLevel == level && _faction.IsForSale(ship.Key)) return true;
            foreach (FactionData data in _roster.Squadrons.Values) if (data.AvailableLevel == level) return true;
            foreach (FactionData data in _roster.MiningFacilities.Values) if (data.AvailableLevel == level) return true;
            foreach (FactionData data in _roster.DefendPlatforms.Values) if (data.AvailableLevel == level) return true;
            foreach (FactionData data in _roster.SuperWeapons.Values) if (data.AvailableLevel == level) return true;
            return false;
        }

        private void HandleDeployed(UnitRequest request) =>
            AnnounceDeployed(request, _capacity.CurrentUnitCapacity);

        private void AnnounceDeployed(UnitRequest request, int unitCapacity)
        {
            if (!(request is ShipUnitRequest) && !(request is SquadronUnitRequest)) return;
            if (!_capReached && unitCapacity >= _capacity.MaxUnitCapacity)
            {
                _capReached = true;
                HandleCapacityRejected();
                return;
            }
            _announcer.Announce(_announcer.Clips.ReinforcementsEnRoute, AnnouncementPriority.Progress);
        }

        private void HandleCapacityRejected() =>
            _announcer.Announce(_announcer.Clips.UnitCapReached, AnnouncementPriority.Notification, CAP_COOLDOWN);

        private void HandleCapacityChanged(int capacity)
        {
            if (capacity < _capacity.MaxUnitCapacity) _capReached = false;
        }

        /// <summary>Owner-only live feedback; restoring replicated state never calls this path.</summary>
        public void AnnounceReplicated(FactionFeedbackKind kind, UnitRequest request, int unitCapacity, int stationLevel)
        {
            switch (kind)
            {
                case FactionFeedbackKind.PurchaseAccepted: HandlePurchaseAccepted(request); break;
                case FactionFeedbackKind.PurchaseCanceled: HandlePurchaseCanceled(request); break;
                case FactionFeedbackKind.UnitProduced: HandleUnitProduced(request); break;
                case FactionFeedbackKind.ResearchCompleted: HandleResearchCompleted(default); break;
                case FactionFeedbackKind.StationUpgraded: AnnounceStationUpgrade(stationLevel); break;
                case FactionFeedbackKind.ReinforcementDeployed: AnnounceDeployed(request, unitCapacity); break;
                case FactionFeedbackKind.CapacityRejected: HandleCapacityRejected(); break;
                case FactionFeedbackKind.ReinforcementPlacementRejected: break;
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown faction feedback.");
            }
        }

        public void LateDispose()
        {
            _faction.PurchaseAccepted -= HandlePurchaseAccepted;
            _faction.PurchaseCanceled -= HandlePurchaseCanceled;
            _faction.StationUpgraded -= HandleStationUpgraded;
            _faction.ResearchCompleted -= HandleResearchCompleted;
            _faction.UnitProduced -= HandleUnitProduced;
            _reinforcements.ReinforcementDeployed -= HandleDeployed;
            _reinforcements.CapacityRejected -= HandleCapacityRejected;
            _capacity.OnCapacityChanged -= HandleCapacityChanged;
        }
    }
}
