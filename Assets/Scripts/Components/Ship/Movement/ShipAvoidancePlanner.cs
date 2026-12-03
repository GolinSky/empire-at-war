using System;
using System.Collections.Generic;
using EmpireAtWar.Components.Radar;
using UnityEngine;
using EmpireAtWar.Models.SkirmishCamera;
using EmpireAtWar.Utils;

namespace EmpireAtWar.Components.Ship.Movement
{
    public static class ShipAvoidancePlanner
    {
        private const int DESTINATION_CANDIDATE_COUNT = 24;

        public static Vector3 ClampToMap(Vector3 point, Vector2Range mapRange, float margin)
        {
            if (mapRange == null)
            {
                throw new ArgumentNullException(nameof(mapRange));
            }

            if (margin < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(margin));
            }

            point.x = Mathf.Clamp(point.x, mapRange.Min.x + margin, mapRange.Max.x - margin);
            point.z = Mathf.Clamp(point.z, mapRange.Min.y + margin, mapRange.Max.y - margin);
            return point;
        }

        public static bool TryResolveDestination(
            Vector3 requestedDestination,
            Vector3 origin,
            IReadOnlyList<ObstacleContact> contacts,
            float shipHeight,
            float heightTolerance,
            float clearance,
            Vector2Range mapRange,
            out Vector3 resolvedDestination)
        {
            if (contacts == null)
            {
                throw new ArgumentNullException(nameof(contacts));
            }

            requestedDestination.y = shipHeight;
            requestedDestination = ClampToMap(requestedDestination, mapRange, clearance);
            if (IsPointClear(
                    requestedDestination,
                    contacts,
                    shipHeight,
                    heightTolerance,
                    clearance))
            {
                resolvedDestination = requestedDestination;
                return false;
            }

            float bestDistance = float.PositiveInfinity;
            resolvedDestination = requestedDestination;
            for (int contactIndex = 0; contactIndex < contacts.Count; contactIndex++)
            {
                ObstacleContact contact = contacts[contactIndex];
                if (!IsRelevant(contact))
                {
                    continue;
                }

                if (!BlocksPoint(
                        requestedDestination,
                        contact,
                        shipHeight,
                        heightTolerance,
                        clearance))
                {
                    continue;
                }

                float safeRadius = contact.Radius + clearance;
                Vector3 fromCenter = requestedDestination - contact.Position;
                fromCenter.y = 0f;
                if (fromCenter.sqrMagnitude <= Mathf.Epsilon)
                {
                    fromCenter = origin - contact.Position;
                    fromCenter.y = 0f;
                }

                float startAngle = fromCenter.sqrMagnitude <= Mathf.Epsilon
                    ? 0f
                    : Mathf.Atan2(fromCenter.z, fromCenter.x);
                for (int candidateIndex = 0;
                     candidateIndex < DESTINATION_CANDIDATE_COUNT;
                     candidateIndex++)
                {
                    float angle = startAngle +
                                  candidateIndex * Mathf.PI * 2f / DESTINATION_CANDIDATE_COUNT;
                    Vector3 candidate = new Vector3(
                        contact.Position.x + Mathf.Cos(angle) * safeRadius,
                        shipHeight,
                        contact.Position.z + Mathf.Sin(angle) * safeRadius);
                    candidate = ClampToMap(candidate, mapRange, clearance);
                    if (!IsPointClear(
                            candidate,
                            contacts,
                            shipHeight,
                            heightTolerance,
                            clearance))
                    {
                        continue;
                    }

                    float distance = (candidate - requestedDestination).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        resolvedDestination = candidate;
                    }
                }
            }

            return bestDistance < float.PositiveInfinity;
        }

        public static bool IsSegmentClear(
            Vector3 start,
            Vector3 end,
            IReadOnlyList<ObstacleContact> contacts,
            float shipHeight,
            float heightTolerance,
            float clearance,
            bool allowEscape = false)
        {
            Vector2 from = new Vector2(start.x, start.z);
            Vector2 to = new Vector2(end.x, end.z);
            for (int i = 0; i < contacts.Count; i++)
            {
                ObstacleContact contact = contacts[i];
                if (!IsRelevant(contact)) continue;
                Vector2 center = new Vector2(contact.Position.x, contact.Position.z);
                float radius = contact.Radius + clearance;
                if (allowEscape && (from - center).sqrMagnitude < radius * radius)
                {
                    // A straight escape is monotonic exactly when its initial radial derivative is nonnegative.
                    if (Vector2.Dot(from - center, to - from) < 0f) return false;
                    continue;
                }
                if (PlanarGeometry.DistanceToSegmentSquared(center, from, to) < radius * radius) return false;
            }
            return true;
        }

        internal static bool IsPointClear(
            Vector3 point,
            IReadOnlyList<ObstacleContact> contacts,
            float shipHeight,
            float heightTolerance,
            float clearance)
        {
            for (int i = 0; i < contacts.Count; i++)
            {
                ObstacleContact contact = contacts[i];
                if (!IsRelevant(contact))
                {
                    continue;
                }

                if (BlocksPoint(
                        point,
                        contact,
                        shipHeight,
                        heightTolerance,
                        clearance))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool BlocksPoint(
            Vector3 point,
            ObstacleContact contact,
            float shipHeight,
            float heightTolerance,
            float clearance)
        {
            if (!IsRelevant(contact))
            {
                return false;
            }

            Vector2 point2D = new Vector2(point.x, point.z);
            Vector2 center = new Vector2(
                contact.Position.x,
                contact.Position.z);
            float safeRadius = contact.Radius + clearance;
            return (point2D - center).sqrMagnitude <
                   safeRadius * safeRadius;
        }

        private static bool IsRelevant(ObstacleContact contact)
        {
            return !contact.IsShip;
        }


    }
}
