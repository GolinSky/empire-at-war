using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public interface IStationHullFacade : IEntityFacade
    {
        float HullBottom { get; }
        float HullTop { get; }

        /// <summary>Planar distance from <paramref name="center"/> that covers the whole hull box.</summary>
        float GetHullRadius(Vector3 center);

        /// <summary>True for the hull bounds box, which pointer picks skip in favor of the level meshes.</summary>
        bool IsHullBox(Collider collider);
    }
}
