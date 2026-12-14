using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Ui.Hud.Map;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class MiniMapUnitMarkerVisibilityTests
    {
        [TestCase(true, MiniMapKind.Ship, MarkType.Ship)]
        [TestCase(false, MiniMapKind.Ship, MarkType.Ship)]
        [TestCase(false, MiniMapKind.Squadron, MarkType.Squadron)]
        public void MarkerUsesHullOrPointAndFiringRevealButStillRejectsCloak(
            bool hasFootprint, MiniMapKind kind, MarkType expectedMarkType)
        {
            GameObject target = new GameObject("Target");
            GameObject source = new GameObject("Source");
            MiniMapData data = ScriptableObject.CreateInstance<MiniMapData>();
            UnitMiniMapMarks marks = null;
            try
            {
                target.transform.position = Vector3.right * 300f;
                var relations = TestPlayers.CreateTeamGame();
                float now = 0f;
                var vision = new VisionService(relations, true, () => now);
                var modifiers = new CombatModifiers();
                var footprint = new ShipVisionFootprintFacade(target.transform, 7, new[]
                {
                    new Vector2(-250f, 0f), new Vector2(50f, -50f), new Vector2(50f, 50f)
                });
                var facades = new List<IEntityFacade>
                {
                    new MiniMapKindFacade(kind), new EntityTransformFacade(target.transform),
                    new CombatModifiersFacade(modifiers)
                };
                if (hasFootprint) facades.Add(footprint);
                var locator = new EntityLocator();
                var slowTicks = new SlowTicks();
                marks = new UnitMiniMapMarks(locator, vision, TestPlayers.CreateLocalPlayer(relations), data,
                    slowTicks, relations);
                marks.Initialize();
                var entity = new Entity(new Health(), locator, facades, TestPlayers.Enemy, 7,
                    Array.Empty<IPooledEntityEvents>());
                entity.Initialize();
                MiniMapMarker marker = data.Markers[0];
                Assert.That(marker.MarkType, Is.EqualTo(expectedMarkType));
                if (kind == MiniMapKind.Squadron)
                    Assert.That(marker.SquadronTeam, Is.EqualTo(relations.Get(TestPlayers.Enemy).Team));
                vision.Register(TestPlayers.Human, source.transform, 100f);

                Assert.That(vision.IsVisible(TestPlayers.Human, target.transform.position), Is.False);
                slowTicks.TickAll();
                Assert.That(marker.Visible, Is.EqualTo(hasFootprint));
                vision.Unregister(source.transform);
                slowTicks.TickAll();
                Assert.That(marker.Visible, Is.False);

                vision.Reveal(TestPlayers.Enemy, 7, 5f);
                vision.Reveal(TestPlayers.Ally, 8, 5f);
                Assert.That(marker.Visible, Is.False, "Other viewers and entity IDs do not reveal this marker.");
                vision.Reveal(TestPlayers.Ally, 7, 5f);
                Assert.That(marker.Visible, Is.True);
                now = 5f;
                vision.Tick();
                Assert.That(marker.Visible, Is.False);
                vision.Reveal(TestPlayers.Ally, 7, 5f);
                Assert.That(marker.Visible, Is.True);
                modifiers.SetCloaked(true);
                slowTicks.TickAll();
                Assert.That(marker.Visible, Is.False);

                entity.LateDispose();
                Assert.That(data.Markers, Is.Empty, "Leaving the locator (despawn, teardown) removes the mark.");
                Assert.That(slowTicks.Count, Is.Zero);
                now = 10f;
                Assert.DoesNotThrow(vision.Tick);
            }
            finally
            {
                if (marks != null) marks.LateDispose();
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private sealed class SlowTicks : ISlowTickService
        {
            private readonly List<ISlowTickable> _tickables = new List<ISlowTickable>();
            public int Count => _tickables.Count;
            public void Add(ISlowTickable tickable) => _tickables.Add(tickable);
            public void Remove(ISlowTickable tickable) => _tickables.Remove(tickable);
            public void TickAll()
            {
                foreach (ISlowTickable tickable in _tickables.ToList()) tickable.SlowTick();
            }
        }

        private sealed class Health : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass => ShipClass.Capital;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 100f;
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed => false;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public bool HasLiveHardPoints => true;
            public bool HasShields => false;
            public PlayerId Owner => TestPlayers.Enemy;
            public IHardPointTarget[] GetShipUnits(HardPointType type) => Array.Empty<IHardPointTarget>();
        }
    }
}
