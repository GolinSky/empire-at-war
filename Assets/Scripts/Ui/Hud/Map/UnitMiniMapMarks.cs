using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Map
{
    /// <summary>
    /// One minimap mark per ship, squadron, mining facility and defense platform, for the whole battle. A mark appears
    /// when its entity enters the locator, follows it on the slow tick, shows hostiles only where the local team sees
    /// them (never cloaked), and goes when the entity dies or leaves the locator (teardown, pool despawn).
    /// </summary>
    public sealed class UnitMiniMapMarks : IInitializable, ILateDisposable
    {
        private readonly IEntityLocator _entities;
        private readonly IVisionService _vision;
        private readonly ILocalPlayer _localPlayer;
        private readonly IPlayerRoster _playerRoster;
        private readonly MiniMapData _miniMapData;
        private readonly ISlowTickService _slowTick;
        private readonly Dictionary<long, UnitMark> _marks = new Dictionary<long, UnitMark>();

        public UnitMiniMapMarks(IEntityLocator entities, IVisionService vision, ILocalPlayer localPlayer,
            MiniMapData miniMapData, ISlowTickService slowTick, IPlayerRoster playerRoster)
        {
            _entities = entities;
            _vision = vision;
            _localPlayer = localPlayer;
            _playerRoster = playerRoster;
            _miniMapData = miniMapData;
            _slowTick = slowTick;
        }

        public void Initialize()
        {
            _entities.EntityAdded += Add;
            _entities.EntityRemoved += Remove;
            _vision.RevealChanged += HandleRevealChanged;
            foreach (IEntity entity in _entities.Entities) Add(entity);
        }

        public void LateDispose()
        {
            _entities.EntityAdded -= Add;
            _entities.EntityRemoved -= Remove;
            _vision.RevealChanged -= HandleRevealChanged;
            foreach (UnitMark mark in _marks.Values) mark.Hide();
            _marks.Clear();
        }

        private void Add(IEntity entity)
        {
            if (_marks.ContainsKey(entity.Id) || entity.Status.IsDestroyed ||
                !entity.TryGetFacade(out IMiniMapKindFacade kind) || kind.Kind == MiniMapKind.None) return;
            var mark = new UnitMark(this, entity, ToMarkType(kind.Kind));
            _marks.Add(entity.Id, mark);
            mark.Show();
        }

        private void Remove(IEntity entity)
        {
            if (!_marks.TryGetValue(entity.Id, out UnitMark mark) || mark.Entity != entity) return;
            _marks.Remove(entity.Id);
            mark.Hide();
        }

        private void HandleRevealChanged(PlayerId viewer, long entityId, bool active)
        {
            if (_localPlayer.IsFriendly(viewer) && _marks.TryGetValue(entityId, out UnitMark mark)) mark.Refresh();
        }

        private static MarkType ToMarkType(MiniMapKind kind) => kind switch
        {
            MiniMapKind.Ship => MarkType.Ship,
            MiniMapKind.Squadron => MarkType.Squadron,
            MiniMapKind.DefendPlatform => MarkType.DefendPlatform,
            MiniMapKind.MiningFacility => MarkType.MiningFacility,
            MiniMapKind.TibannaGasStation => MarkType.TibannaGasStation,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind has no minimap mark.")
        };

        private sealed class UnitMark : ISlowTickable
        {
            private readonly UnitMiniMapMarks _owner;
            private readonly Transform _transform;
            private readonly CombatModifiers _modifiers;
            private readonly IVisionFootprintFacade _footprint;
            private readonly MarkType _type;
            private MiniMapMarker _marker;

            public UnitMark(UnitMiniMapMarks owner, IEntity entity, MarkType type)
            {
                _owner = owner;
                Entity = entity;
                _type = type;
                _transform = entity.GetFacade<IEntityTransformFacade>().Transform;
                _modifiers = entity.GetFacade<ICombatModifiersFacade>().Modifiers;
                entity.TryGetFacade(out _footprint);
            }

            public IEntity Entity { get; }

            private bool IsFriendly => _owner._localPlayer.IsFriendly(Entity.Owner);

            public void Show()
            {
                TeamId squadronTeam = _type == MarkType.Squadron
                    ? _owner._playerRoster.Get(Entity.Owner).Team : default;
                _marker = new MiniMapMarker(_type, Entity.Owner, squadronTeam);
                Vector3 position = _transform.position;
                _marker.SetPosition(position.x, position.z);
                _marker.SetVisible(IsFriendly);
                _owner._miniMapData.AddMarker(_marker);
                Entity.Status.OnDestroy += HandleDestroyed;
                _owner._slowTick.Add(this);
            }

            public void Hide()
            {
                if (_marker == null) return;
                Entity.Status.OnDestroy -= HandleDestroyed;
                _owner._slowTick.Remove(this);
                _marker.SetVisible(false);
                _owner._miniMapData.RemoveMarker(_marker);
                _marker = null;
            }

            public void SlowTick()
            {
                if (_marker == null) return;
                if (Entity.Status.IsDestroyed)
                {
                    _owner.Remove(Entity);
                    return;
                }

                Refresh();
            }

            public void Refresh()
            {
                if (_marker == null) return;
                Vector3 position = _transform.position;
                _marker.SetPosition(position.x, position.z);
                IVisionService vision = _owner._vision;
                PlayerId viewer = _owner._localPlayer.Id;
                _marker.SetVisible(IsFriendly || !_modifiers.IsCloaked &&
                    (_footprint != null
                        ? vision.IsVisible(viewer, _footprint)
                        : vision.IsRevealed(viewer, Entity.Id) || vision.IsVisible(viewer, position)));
            }

            private void HandleDestroyed() => _owner.Remove(Entity);
        }
    }
}
