#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Writes where each ordered ship flies to into its order record: the end of the first route it gets after the
    /// order. Ships plan some frames later, so the caller polls. A ship that needs no new route gets no entry.
    /// </summary>
    public sealed class ScenarioRouteEnds
    {
        private readonly IEntityLocator _locator;
        private readonly Dictionary<long, (Vector3[] OldRoute, ScenarioManifest.OrderRecord Order)> _waiting =
            new Dictionary<long, (Vector3[] OldRoute, ScenarioManifest.OrderRecord Order)>();
        private readonly List<long> _done = new List<long>();

        public ScenarioRouteEnds(IEntityLocator locator)
        {
            _locator = locator;
        }

        /// <summary>A newer order of a ship replaces the one it still waited for.</summary>
        public void Track(ScenarioManifest.OrderRecord order)
        {
            foreach (long id in order.entityIds)
            {
                _waiting.Remove(id);
                if (order.kind != ScenarioFile.OrderSetup.STOP)
                {
                    _waiting.Add(id, (RouteOf(id), order));
                }
            }
        }

        public void Poll()
        {
            _done.Clear();
            foreach (KeyValuePair<long, (Vector3[] OldRoute, ScenarioManifest.OrderRecord Order)> pair in _waiting)
            {
                Vector3[] route = RouteOf(pair.Key);
                if (route.Length == 0 || ReferenceEquals(route, pair.Value.OldRoute))
                {
                    continue;
                }

                Vector3 end = route[route.Length - 1];
                pair.Value.Order.receiverDestinations.Add(new ScenarioManifest.ShipDestination
                    { entityId = pair.Key, destination = new[] { end.x, end.z } });
                _done.Add(pair.Key);
            }

            foreach (long id in _done)
            {
                _waiting.Remove(id);
            }
        }

        // A destroyed ship flies nowhere.
        private Vector3[] RouteOf(long id) => _locator.TryGetEntity(id, out IEntity ship)
            ? ship.GetFacade<IShipRouteReplicaFacade>().Route
            : Array.Empty<Vector3>();
    }
}
#endif
