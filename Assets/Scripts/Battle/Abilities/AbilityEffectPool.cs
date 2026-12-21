using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Reuses ability visuals (beams, ability shots, ion pulse waves) per prefab instead of an Instantiate and Destroy
    /// on every use: a copy costs 4–16 ms, the first 16–58 ms. A shot returns when its flight completes; a beam or
    /// view is returned by its ability, after its fade when it has one. No tick: due returns are taken on the next
    /// <see cref="Get{T}"/>, so a faded beam just waits idle until then.
    /// </summary>
    public sealed class AbilityEffectPool
    {
        private readonly Dictionary<Component, Stack<Component>> _idle = new Dictionary<Component, Stack<Component>>();
        private readonly Dictionary<Component, Component> _prefabs = new Dictionary<Component, Component>();
        private readonly List<(Component View, float At)> _delayed = new List<(Component, float)>();
        private readonly Action<ShotEffect, int> _onShotCompleted;

        public AbilityEffectPool()
        {
            _onShotCompleted = OnShotCompleted;
        }

        public T Get<T>(T prefab) where T : Component
        {
            TakeDueReturns();
            if (_idle.TryGetValue(prefab, out Stack<Component> idle))
            {
                while (idle.Count > 0)
                {
                    var view = (T)idle.Pop();
                    // The scene can destroy an idle view on unload.
                    if (view == null) continue;
                    if (view is ShotEffect shot) shot.enabled = true;
                    else view.gameObject.SetActive(true);
                    return view;
                }
            }

            T created = Object.Instantiate(prefab);
            _prefabs[created] = prefab;
            return created;
        }

        /// <summary>The shot comes back when its flight and impact complete (in place of RetireAfterCompletion).</summary>
        public void ReturnOnCompletion(ShotEffect shot)
        {
            if (!shot.IsLeaseActive)
            {
                Return(shot);
                return;
            }
            shot.EffectCompleted += _onShotCompleted;
        }

        /// <summary>Stops a shot in flight and takes it back (in place of CancelAndDestroy).</summary>
        public void Cancel(ShotEffect shot)
        {
            shot.EffectCompleted -= _onShotCompleted;
            Return(shot);
        }

        public void Return(Component view, float delaySeconds = 0f)
        {
            if (delaySeconds > 0f)
            {
                // Visual timing, like the beam fade it waits for.
                _delayed.Add((view, Time.time + delaySeconds));
                return;
            }
            if (view == null || !_prefabs.TryGetValue(view, out Component prefab)) return;

            if (view is ShotEffect shot) shot.CancelForReuse();
            else view.gameObject.SetActive(false);
            if (!_idle.TryGetValue(prefab, out Stack<Component> idle))
            {
                idle = new Stack<Component>();
                _idle.Add(prefab, idle);
            }
            idle.Push(view);
        }

        private void TakeDueReturns()
        {
            float now = Time.time;
            for (int i = _delayed.Count - 1; i >= 0; i--)
            {
                if (_delayed[i].At > now) continue;
                Component view = _delayed[i].View;
                _delayed.RemoveAt(i);
                Return(view);
            }
        }

        private void OnShotCompleted(ShotEffect shot, int leaseId)
        {
            shot.EffectCompleted -= _onShotCompleted;
            Return(shot);
        }
    }
}
