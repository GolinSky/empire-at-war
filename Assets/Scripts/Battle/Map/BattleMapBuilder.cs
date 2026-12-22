using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Camera;
using VContainer;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Spawns a generated <see cref="MapLayout"/>: relays, capture sites, asteroid fields and border.
    /// Home (non-capturable) zones stay layout data only; nothing is spawned for them.</summary>
    public sealed class BattleMapBuilder : MonoBehaviour
    {
        private const float FRAME_SLICE_SECONDS = 0.008f;
        private const float FIELD_VOLUME_MESH_HEIGHT = 2f;

        [SerializeField] private ReinforcementZoneComponent zonePrefab;
        [SerializeField] private ReinforcementZoneComponent mainZonePrefab;
        [SerializeField] private CaptureSiteComponent miningSitePrefab;
        [SerializeField] private CaptureSiteComponent satelliteSitePrefab;
        [SerializeField] private CaptureSiteComponent dockSitePrefab;
        [SerializeField, Tooltip("Invisible impassable cylinder: unit-diameter, two-unit-tall convex collider.")]
        private MapObstacle fieldVolumePrefab;
        [SerializeField] private GameObject[] largeRockPrefabs;
        [SerializeField] private GameObject[] mediumRockPrefabs;
        [SerializeField] private GameObject[] debrisRockPrefabs;
        [SerializeField] private Transform zoneRoot;
        [SerializeField] private Transform siteRoot;
        [SerializeField] private Transform fieldRoot;
        [SerializeField] private LineRenderer borderLine;
        [SerializeField] private MapSpaceDust spaceDust;
        [SerializeField] private HazardCloud hazardPrefab;
        [SerializeField] private DecorAsteroidRenderer decorRenderer;
        [SerializeField] private AsteroidFieldAmbience fieldAmbience;
        private ICameraService _camera;
        private IReadOnlyList<IMapBoundsListener> _boundsListeners;
        private MapGenerationSettings _generationSettings;
        private CaptureSiteData _siteData;
        private readonly List<MapObstacle> _obstacles = new List<MapObstacle>();
        private readonly List<ReinforcementZoneComponent> _zoneViews = new List<ReinforcementZoneComponent>();

        [SerializeField] private float borderHeight;

        public MapFeatureRadii FeatureRadii =>
            new MapFeatureRadii(zonePrefab.Radius,
                _siteData.GetSettings(CaptureSiteKind.Mining).Radius * Mathf.Max(Mathf.Abs(miningSitePrefab.transform.lossyScale.x), Mathf.Abs(miningSitePrefab.transform.lossyScale.z)), mainZonePrefab.Radius,
                dockSitePrefab.HullRadius);

        public IReadOnlyList<ReinforcementZoneComponent> ZoneViews => _zoneViews;
        public CaptureSiteComponent[] SiteViews { get; private set; }
        public IReadOnlyList<MapObstacle> Obstacles => _obstacles;

        [Inject]
        private void Construct(IReadOnlyList<IMapBoundsListener> boundsListeners, MapGenerationSettings generationSettings, ICameraService camera,
            CaptureSiteData siteData)
        {
            _boundsListeners = boundsListeners;
            _generationSettings = generationSettings;
            _camera = camera;
            _siteData = siteData;
        }

        /// <summary>Spawns the layout over several frames, at most <see cref="FRAME_SLICE_SECONDS"/> per frame.</summary>
        public async Awaitable BuildAsync(MapLayout layout, PlanetAtmosphere atmosphere, CancellationToken cancellationToken)
        {
            // Fog first: spawned colliders are hover-tested against the fog from their first frame.
            UpdateBounds(layout.SizeRange);
            spaceDust.Configure(layout.SizeRange.Min, layout.SizeRange.Max, layout.EdgeMargin);
            spaceDust.ApplyAtmosphere(atmosphere);
            decorRenderer.Configure(layout.DecorRocks, _camera.SceneCamera);
            fieldAmbience.Configure(layout.Fields);
            float sliceStart = Time.realtimeSinceStartup;

            foreach (MapDecorationSpot decoration in layout.Decorations)
            {
                decoration.Spawn(fieldRoot);
                sliceStart = await YieldWhenSliceSpent(sliceStart, cancellationToken);
            }

            foreach (HazardShape hazard in layout.Hazards)
            {
                HazardCloud view = Instantiate(hazardPrefab, fieldRoot);
                view.Configure(hazard, _generationSettings.HazardFloor, _generationSettings.HazardCeiling);
                sliceStart = await YieldWhenSliceSpent(sliceStart, cancellationToken);
            }

            foreach (ZoneSpot zone in layout.Zones)
            {
                if (!zone.IsCapturable) continue;
                ReinforcementZoneComponent relay = Instantiate(zone.IsMain ? mainZonePrefab : zonePrefab,
                    zone.Center, Quaternion.identity, zoneRoot);
                relay.Configure(zone.Owner, zone.IsCapturable, zone.IsMain);
                _zoneViews.Add(relay);
                sliceStart = await YieldWhenSliceSpent(sliceStart, cancellationToken);
            }

            SiteViews = new CaptureSiteComponent[layout.Sites.Count];
            for (int i = 0; i < SiteViews.Length; i++)
            {
                SiteSpot site = layout.Sites[i];
                CaptureSiteComponent prefab = site.Kind switch
                {
                    CaptureSiteKind.Mining => miningSitePrefab,
                    CaptureSiteKind.Satellite => satelliteSitePrefab,
                    CaptureSiteKind.Dock => dockSitePrefab,
                    _ => throw new System.ArgumentOutOfRangeException(nameof(site.Kind), site.Kind, "Unknown capture site kind.")
                };
                SiteViews[i] = Instantiate(prefab, site.Center, Quaternion.identity, siteRoot);
                SiteViews[i].Configure(site.Kind, site.Owner, site.PointId);
                SiteViews[i].ConfigureSettings(_siteData.GetSettings(site.Kind));
                _obstacles.AddRange(SiteViews[i].RockObstacles);
                sliceStart = await YieldWhenSliceSpent(sliceStart, cancellationToken);
            }

            for (int i = 0; i < layout.Fields.Count; i++)
            {
                AsteroidField field = layout.Fields[i];
                Transform root = new GameObject($"AsteroidField_{i}").transform;
                root.SetParent(fieldRoot, false);
                // Ships whose hull lies wholly below the field floor pass beneath it.
                float volumeCenterY = (field.Floor + field.Ceiling) * 0.5f;
                float volumeHeight = field.Ceiling - field.Floor;
                foreach (FieldVolume volume in field.Volumes)
                {
                    Vector3 center = new Vector3(volume.Center.x, volumeCenterY, volume.Center.z);
                    MapObstacle obstacle = Instantiate(fieldVolumePrefab, center, Quaternion.identity, root);
                    obstacle.transform.localScale = new Vector3(volume.Radius * 2f,
                        volumeHeight / FIELD_VOLUME_MESH_HEIGHT, volume.Radius * 2f);
                    _obstacles.Add(obstacle);
                }

                for (int j = 0; j < field.Rocks.Count; j++)
                {
                    SpawnRock(field.Rocks[j], j, root);
                    sliceStart = await YieldWhenSliceSpent(sliceStart, cancellationToken);
                }
            }
        }

        private static async Awaitable<float> YieldWhenSliceSpent(float sliceStart, CancellationToken cancellationToken)
        {
            if (Time.realtimeSinceStartup - sliceStart < FRAME_SLICE_SECONDS)
            {
                return sliceStart;
            }

            await Awaitable.NextFrameAsync(cancellationToken);
            return Time.realtimeSinceStartup;
        }

        private void SpawnRock(AsteroidSpot rock, int index, Transform root)
        {
            GameObject[] prefabs = rock.Size switch
            {
                AsteroidSize.Large => largeRockPrefabs,
                AsteroidSize.Medium => mediumRockPrefabs,
                _ => debrisRockPrefabs
            };
            GameObject prefab = prefabs[index % prefabs.Length];
            GameObject instance = Instantiate(prefab, rock.Position, Quaternion.Euler(rock.Rotation), root);
            instance.transform.localScale = prefab.transform.localScale * rock.Scale;
        }

        public void UpdateBounds(Vector2Range bounds)
        {
            foreach (IMapBoundsListener listener in _boundsListeners)
                listener.OnBoundsChanged(bounds);
            Vector2 min = bounds.Min;
            Vector2 max = bounds.Max;
            spaceDust.Configure(min, max, 0f);
            borderLine.loop = true;
            borderLine.positionCount = 4;
            borderLine.SetPosition(0, new Vector3(min.x, borderHeight, min.y));
            borderLine.SetPosition(1, new Vector3(min.x, borderHeight, max.y));
            borderLine.SetPosition(2, new Vector3(max.x, borderHeight, max.y));
            borderLine.SetPosition(3, new Vector3(max.x, borderHeight, min.y));
        }
    }
}
