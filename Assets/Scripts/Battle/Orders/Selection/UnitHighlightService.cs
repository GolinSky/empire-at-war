using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Camera.Cinematic;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public sealed class UnitHighlightService : IInitializable, ITickable, ILateDisposable
    {
        private static readonly int HOVER_COLOR_ID = Shader.PropertyToID("_UnitOutlineHoverColor");
        private static readonly int SELECTED_COLOR_ID = Shader.PropertyToID("_UnitOutlineSelectedColor");
        private static readonly int ATTACK_COLOR_ID = Shader.PropertyToID("_UnitOutlineAttackColor");
        private static readonly int OUTLINE_WIDTH_ID = Shader.PropertyToID("_UnitOutlineWidth");

        private readonly UnitHighlightSettings _settings;
        private readonly IUnitOrderService _orders;
        private readonly ILocalPlayer _localPlayer;
        private readonly IEntityLocator _entities;
        private readonly ICinematicCameraModelObserver _cinematic;
        private readonly List<(IEntity Entity, IHighlightFacade Facade, float ExpiresAt)> _targets = new();
        private bool _outlinesHidden;

        public UnitHighlightService(UnitHighlightSettings settings, IUnitOrderService orders,
            ILocalPlayer localPlayer, IEntityLocator entities, ICinematicCameraModelObserver cinematic)
        {
            _settings = settings;
            _orders = orders;
            _localPlayer = localPlayer;
            _entities = entities;
            _cinematic = cinematic;
        }

        public void Initialize()
        {
            Shader.SetGlobalVector(HOVER_COLOR_ID, _settings.HoverColor.linear);
            Shader.SetGlobalVector(SELECTED_COLOR_ID, _settings.SelectedColor.linear);
            Shader.SetGlobalVector(ATTACK_COLOR_ID, _settings.AttackColor.linear);
            Shader.SetGlobalFloat(OUTLINE_WIDTH_ID, _settings.OutlineWidth);
            _orders.OrderIssued += HandleOrder;
            _entities.EntityRemoved += HandleEntityRemoved;
        }

        public void Tick()
        {
            // Outlines are a render pass, not a layer, so the cinema culling mask cannot hide them.
            if (_cinematic.IsActive != _outlinesHidden)
            {
                _outlinesHidden = _cinematic.IsActive;
                Shader.SetGlobalFloat(OUTLINE_WIDTH_ID, _outlinesHidden ? 0f : _settings.OutlineWidth);
            }

            float now = Time.time;
            for (int i = _targets.Count - 1; i >= 0; i--)
            {
                var target = _targets[i];
                if (now >= target.ExpiresAt || target.Entity.Status.IsDestroyed ||
                    !target.Entity.Status.HasUnits || target.Entity.IsHiddenByFog())
                    ClearAt(i);
            }
        }

        public void LateDispose()
        {
            _orders.OrderIssued -= HandleOrder;
            _entities.EntityRemoved -= HandleEntityRemoved;
            for (int i = _targets.Count - 1; i >= 0; i--)
                ClearAt(i);
        }

        private void HandleOrder(UnitOrder order)
        {
            if (order.Action != UnitOrderAction.Attack || !_localPlayer.IsLocal(order.Issuer) ||
                order.Target == null || !_localPlayer.IsHostile(order.Target.Owner) ||
                order.Target.Status.IsDestroyed || !order.Target.Status.HasUnits ||
                order.Target.IsHiddenByFog() ||
                !_entities.TryGetEntity(order.Target.Id, out IEntity current) ||
                !ReferenceEquals(current, order.Target) ||
                !order.Target.TryGetFacade(out IHighlightFacade facade))
                return;

            float expiresAt = Time.time + _settings.AttackDuration;
            for (int i = 0; i < _targets.Count; i++)
            {
                if (!ReferenceEquals(_targets[i].Entity, order.Target)) continue;
                _targets[i] = (order.Target, facade, expiresAt);
                return;
            }

            facade.SetAttackTargeted(true);
            _targets.Add((order.Target, facade, expiresAt));
        }

        private void HandleEntityRemoved(IEntity entity)
        {
            for (int i = _targets.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_targets[i].Entity, entity))
                    ClearAt(i);
        }

        private void ClearAt(int index)
        {
            _targets[index].Facade.SetAttackTargeted(false);
            _targets.RemoveAt(index);
        }
    }
}
