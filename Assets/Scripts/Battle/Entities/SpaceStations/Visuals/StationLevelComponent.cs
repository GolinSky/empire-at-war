using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public sealed class StationLevelComponent : MonoBehaviour
    {
        [Tooltip("Explicit model mapping: element 0 is level 1, through element 4 for level 5.")]
        [SerializeField] private StationLevelArt[] levelModels;
        [SerializeField] private BoxCollider hullCollider;
        [Tooltip("Gameplay hardpoints; each model's mounts place them by hardpoint id.")]
        [SerializeField] private HardPoint[] hardPoints;
        [SerializeField] private Transform launchPoint;
        [SerializeField] private RectTransform selectionMarker;
        [SerializeField] private Shield shield;
        [SerializeField] private MeshFilter shieldMesh;
        [Tooltip("EmpireAtWar/Ship Wreck: destroyed mount art floats off and dissolves on copies of its materials.")]
        [SerializeField] private Shader wreckShader;

        private readonly Dictionary<GameObject, StationMountWreck> _mountWrecks = new Dictionary<GameObject, StationMountWreck>();
        private HardPointHealthObserver[] _observers;
        private UnitWreckData _mountWreckData;

        public StationLevelArt CurrentModel { get; private set; }
        public BoxCollider HullCollider => hullCollider;

        private void Awake()
        {
            _observers = new HardPointHealthObserver[hardPoints.Length];
            for (int index = 0; index < hardPoints.Length; index++)
            {
                _observers[index] = new HardPointHealthObserver(hardPoints[index].Id, HandleHardPointHealth);
                ((INotifier<float>)hardPoints[index]).AddObserver(_observers[index]);
            }
        }

        private void OnDestroy()
        {
            for (int index = 0; index < hardPoints.Length; index++)
            {
                ((INotifier<float>)hardPoints[index]).RemoveObserver(_observers[index]);
            }

            foreach (StationMountWreck wreck in _mountWrecks.Values)
            {
                wreck.Dispose();
            }
        }

        /// <summary>
        /// Look and timing of destroyed mount art: the station wreck of the current level. Without it, destroyed
        /// mount art just hides (a faction with no station wrecks).
        /// </summary>
        public void SetMountWreck(UnitWreckData data)
        {
            _mountWreckData = data;
        }

        public void ApplyLevel(int level)
        {
            StationLevelArt next = levelModels[level - 1];
            foreach (StationLevelArt model in levelModels)
            {
                model.gameObject.SetActive(model == next);
            }

            CurrentModel = next;
            Bounds bounds = next.HullBounds;
            hullCollider.center = bounds.center;
            hullCollider.size = bounds.size;
            foreach (StationMount mount in next.Mounts)
            {
                HardPoint hardPoint = GetHardPoint(mount.HardPointId);
                hardPoint.transform.position = mount.Point.position;
                if (mount.Art == null) continue;
                // A level swap does not replay a break: art destroyed before it just stays hidden.
                if (_mountWrecks.TryGetValue(mount.Art, out StationMountWreck wreck)) wreck.Restore();
                mount.Art.SetActive(!hardPoint.IsDestroyed);
            }

            launchPoint.position = next.LaunchExit.position;
            selectionMarker.localPosition = new Vector3(bounds.center.x, bounds.min.y - 2f, bounds.center.z);
            float selectionSize = Mathf.Max(bounds.size.x, bounds.size.z);
            selectionMarker.sizeDelta = Vector2.one * selectionSize;
            shield.transform.localPosition = next.ShieldCenter;
            shield.SetHull(shieldMesh, next.ShieldMesh, next.ShieldPlanes);
        }

        private void HandleHardPointHealth(int hardPointId, float healthPercentage)
        {
            if (CurrentModel == null) return;
            foreach (StationMount mount in CurrentModel.Mounts)
            {
                if (mount.HardPointId != hardPointId || mount.Art == null) continue;
                if (healthPercentage > 0f) RestoreArt(mount.Art);
                else BreakArt(mount.Art);
            }
        }

        private void RestoreArt(GameObject art)
        {
            if (_mountWrecks.TryGetValue(art, out StationMountWreck wreck)) wreck.Restore();
            art.SetActive(true);
        }

        // Live art breaks off and floats away; art already hidden (destroyed before a level swap) stays hidden.
        private void BreakArt(GameObject art)
        {
            if (_mountWreckData == null || !art.activeSelf)
            {
                art.SetActive(false);
                return;
            }

            if (!_mountWrecks.TryGetValue(art, out StationMountWreck wreck))
            {
                wreck = new StationMountWreck(art, CurrentModel.HullRenderers);
                _mountWrecks.Add(art, wreck);
            }

            Vector3 stationCenter = CurrentModel.transform.TransformPoint(CurrentModel.HullBounds.center);
            // Time.time is the clock of the shader's _Time.y (visual only, as UnitWreckService).
            wreck.Break(wreckShader, _mountWreckData, stationCenter, Time.time, Random.value);
        }

        private HardPoint GetHardPoint(int id)
        {
            foreach (HardPoint hardPoint in hardPoints)
            {
                if (hardPoint.Id == id) return hardPoint;
            }

            throw new System.ArgumentException($"{name} has no hardpoint with id {id}.");
        }
    }
}
