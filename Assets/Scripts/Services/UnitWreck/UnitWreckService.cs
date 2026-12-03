using System;
using System.Collections.Generic;
using EmpireAtWar.Mvc;
using EmpireAtWar.Services.Pooling;
using EmpireAtWar.ViewComponents.Wreck;
using UnityEngine;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Services.UnitWreck
{
    /// <summary>
    /// Owns every wreck in the battle: one pool per <see cref="UnitWreckData"/>, and the lifetime of each
    /// active wreck. The wreck animates itself in the shader; this class only hands it out and takes it back.
    /// Time is <see cref="Time.time"/>, the clock the shader's _Time.y follows in Play Mode.
    /// Not timeSinceLevelLoad: that resets when the battle loads, _Time.y does not.
    /// </summary>
    public sealed class UnitWreckService : IUnitWreckService, ITickable, IOrderedDisposable
    {
        private readonly IAssetService _assetService;

        private readonly Dictionary<UnitWreckData, ViewPool<UnitWreckVfx>> _pools =
            new Dictionary<UnitWreckData, ViewPool<UnitWreckVfx>>();
        private readonly List<ActiveWreck> _activeWrecks = new List<ActiveWreck>();
        private readonly System.Random _random = new System.Random();

        public UnitWreckService(IAssetService assetService)
        {
            _assetService = assetService;
        }

        public void Dispose()
        {
            Clear();

            foreach (ViewPool<UnitWreckVfx> pool in _pools.Values)
            {
                pool.Dispose();
            }

            _pools.Clear();
        }

        public void Clear()
        {
            for (int i = _activeWrecks.Count - 1; i >= 0; i--) Release(i);
        }

        public void Spawn(UnitWreckData data, Transform unit, uint renderUserValue, float delay)
        {
            if (CountActive(data) >= data.MaxActive)
            {
                ReleaseOldest(data);
            }

            float startTime = Time.time + delay;
            WreckCutPlan cutPlan = WreckCutPlan.Create(data.MinParts, data.MaxParts, data.MinCutRatio, data.MaxCutRatio, _random);
            UnitWreckVfx view = GetPool(data).Get();
            view.Show(unit.position, unit.rotation, renderUserValue, startTime,
                cutPlan, (float)_random.NextDouble(), data);
            _activeWrecks.Add(new ActiveWreck(data, view, startTime + data.Lifetime));
        }

        public void Tick()
        {
            float now = Time.time;
            for (int i = _activeWrecks.Count - 1; i >= 0; i--)
            {
                if (now >= _activeWrecks[i].EndTime)
                {
                    Release(i);
                }
            }
        }

        private ViewPool<UnitWreckVfx> GetPool(UnitWreckData data)
        {
            if (_pools.TryGetValue(data, out ViewPool<UnitWreckVfx> pool))
            {
                return pool;
            }

            pool = new ViewPool<UnitWreckVfx>(prefab: _assetService.LoadComponent<UnitWreckVfx>(data.PrefabKey),
                rootName: $"UnitWrecks_{data.name}", hide: view => view.Hide(),
                maxSize: data.MaxActive);
            _pools.Add(data, pool);
            return pool;
        }

        private int CountActive(UnitWreckData data)
        {
            int count = 0;
            foreach (ActiveWreck wreck in _activeWrecks)
            {
                if (wreck.Data == data) count++;
            }

            return count;
        }

        private void ReleaseOldest(UnitWreckData data)
        {
            // Wrecks are appended in spawn order, so the first match is the oldest.
            for (int i = 0; i < _activeWrecks.Count; i++)
            {
                if (_activeWrecks[i].Data == data)
                {
                    Release(i);
                    return;
                }
            }
        }

        private void Release(int index)
        {
            ActiveWreck wreck = _activeWrecks[index];
            _activeWrecks.RemoveAt(index);
            _pools[wreck.Data].Release(wreck.View);
        }

        private readonly struct ActiveWreck
        {
            public UnitWreckData Data { get; }
            public UnitWreckVfx View { get; }
            public float EndTime { get; }

            public ActiveWreck(UnitWreckData data, UnitWreckVfx view, float endTime)
            {
                Data = data;
                View = view;
                EndTime = endTime;
            }
        }
    }
}
