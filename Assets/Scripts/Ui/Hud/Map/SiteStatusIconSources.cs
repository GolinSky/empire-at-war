using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Map
{
    public sealed class SiteStatusIconSources : IInitializable, ILateDisposable
    {
        private readonly IReadOnlyList<ICaptureSiteStatusEvents> _sites;
        private readonly IRelayStatusEvents _relays;
        private readonly ILocalPlayer _localPlayer;
        private readonly Dictionary<object, int> _indices = new Dictionary<object, int>();
        private readonly List<Vector3> _positions = new List<Vector3>();
        private readonly List<int> _revisions = new List<int>();
        public SiteStatusIconModel Model { get; } = new SiteStatusIconModel();
        public int Version { get; private set; }
        public int Count => _positions.Count;
        public Vector3 GetPosition(int source) => _positions[source];
        public int GetRevision(int source) => _revisions[source];

        public SiteStatusIconSources(IReadOnlyList<ICaptureSiteStatusEvents> sites,
            IRelayStatusEvents relays, ILocalPlayer localPlayer)
        {
            _sites = sites;
            _relays = relays;
            _localPlayer = localPlayer;
        }

        public void Initialize()
        {
            foreach (ICaptureSiteStatusEvents source in _sites)
            {
                source.SitesChanged += Rebuild;
                source.StatusChanged += OnSiteChanged;
            }
            _relays.RelaySourcesChanged += Rebuild;
            _relays.RelayOwnershipChanged += OnRelayChanged;
            Rebuild();
        }

        private void Rebuild()
        {
            _indices.Clear();
            _positions.Clear();
            _revisions.Clear();
            foreach (ICaptureSiteStatusEvents source in _sites)
                foreach (ICaptureSite site in source.Sites) Add(site, site.FacilityPosition);
            foreach (var relay in _relays.Zones)
                if (relay.IsCapturable) Add(relay, relay.Center);
            Model.Reset(Count);
            foreach (ICaptureSiteStatusEvents source in _sites)
                foreach (ICaptureSite site in source.Sites) Restore(site);
            Version++;
        }

        private void Add(object identity, Vector3 position)
        {
            _indices.Add(identity, _positions.Count);
            _positions.Add(position);
            _revisions.Add(0);
        }

        private void Restore(ICaptureSite site)
        {
            int index = _indices[site];
            Model.Clear(index);
            if (_localPlayer.IsLocal(site.Owner) && site.State == CaptureSiteState.Owned && TakesFacility(site))
                Model.RestoreBuildAvailable(index);
        }

        // The dock builds nothing: its capture shows, a build reminder never does.
        private static bool TakesFacility(ICaptureSite site) => site.Kind != CaptureSiteKind.Dock;

        private void OnSiteChanged(CaptureSiteStatusChange change)
        {
            int index = _indices[change.Site];
            _revisions[index]++;
            _positions[index] = change.Position;
            switch (change.Transition)
            {
                case CaptureSiteStatusTransition.Baseline:
                    Restore(change.Site);
                    break;
                case CaptureSiteStatusTransition.Captured:
                    if (_localPlayer.IsLocal(change.Owner) && change.Site.State == CaptureSiteState.Owned)
                        Model.Show(index, SiteStatusIconState.Captured,
                            showBuildReminder: TakesFacility(change.Site));
                    else Model.Dismiss(index);
                    break;
                case CaptureSiteStatusTransition.Built:
                case CaptureSiteStatusTransition.ConstructionStarted:
                case CaptureSiteStatusTransition.OwnershipLost:
                    Model.Dismiss(index);
                    break;
                case CaptureSiteStatusTransition.Destroyed:
                    if (_localPlayer.IsLocal(change.PreviousOwner))
                        Model.Show(index, SiteStatusIconState.Destroyed);
                    else Model.Dismiss(index);
                    break;
            }
        }

        private void OnRelayChanged(RelayOwnershipChange change)
        {
            int index = _indices[change.Zone];
            _revisions[index]++;
            _positions[index] = change.Position;
            if (_localPlayer.IsLocal(change.Owner))
                Model.Show(index, SiteStatusIconState.Captured);
            else Model.Dismiss(index);
        }

        public void LateDispose()
        {
            foreach (ICaptureSiteStatusEvents source in _sites)
            {
                source.SitesChanged -= Rebuild;
                source.StatusChanged -= OnSiteChanged;
            }
            _relays.RelaySourcesChanged -= Rebuild;
            _relays.RelayOwnershipChanged -= OnRelayChanged;
            _indices.Clear();
            _positions.Clear();
            _revisions.Clear();
            Model.Reset(0);
            Version++;
        }
    }
}
