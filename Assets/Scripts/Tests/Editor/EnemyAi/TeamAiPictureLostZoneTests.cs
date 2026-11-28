using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Components.Movement.Formation;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.EnemyFaction.Models.Combat;
using EmpireAtWar.Entities.EnemyFaction.Models.Intel;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Models.ReinforcementZones;
using EmpireAtWar.Presenters.ReinforcementZones;
using EmpireAtWar.Services.Enemy;
using EmpireAtWar.Services.ReinforcementZones;
using EmpireAtWar.Views.ReinforcementZones;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    // 2026-11-27 online match: the intercept stopped the moment the relay flipped, and the relay was never retaken.
    // A zone the team lost stays an armada asset (LostZone) for LOST_ZONE_RETAKE_SECONDS.
    [Category("EnemyAi")]
    public sealed class TeamAiPictureLostZoneTests
    {
        private static readonly Vector3 ZONE_CENTRE = new Vector3(2000f, 0f, 0f);

        [Test]
        public void LostZone_StaysAnArmadaAssetForTheRetakeWindow()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            PlayerSlot ai = roster.Get(TestPlayers.Enemy);
            var intel = new HostileIntelModel();
            var zones = new ZoneSource();
            ReinforcementZone zone = new ReinforcementZone(new ZoneView(ZONE_CENTRE),
                TestPlayers.CreateLocalPlayer(roster), new ReinforcementZoneModel(roster, TestPlayers.Enemy, 10f, 1f, true));
            zones.Items.Add(zone);
            var picture = new TeamAiPicture(ai.Team, TestPlayers.Enemy, intel, roster, zones, ShipCatalog(),
                new AiWorldSnapshot(new EntityLocator()));

            Assert.That(KindAt(picture, intel, 0f), Is.EqualTo(ArmadaAssetKind.HeldZone));

            zone.Restore(TestPlayers.Human, PlayerId.None, 0f, false);
            Assert.That(KindAt(picture, intel, 10f), Is.EqualTo(ArmadaAssetKind.LostZone));
            Assert.That(picture.Armadas[0].ThreatensHeldAsset, Is.False, "A lost zone is not a held asset.");

            Assert.That(KindAt(picture, intel, 10f + TeamAiPicture.LOST_ZONE_RETAKE_SECONDS + 1f),
                Is.EqualTo(ArmadaAssetKind.None), "The retake window closes.");
        }

        // Two hostile ships stand in the zone at the given time.
        private static ArmadaAssetKind KindAt(TeamAiPicture picture, HostileIntelModel intel, float now)
        {
            for (int id = 1; id <= 2; id++)
                intel.Report(new HostileSighting(id, UnitTypeId.Ship(ShipType.Venator), TestPlayers.Human,
                    new FormationPoint(ZONE_CENTRE.x + id * 50f, ZONE_CENTRE.z), 100f, 0f, 1f, now));
            picture.Refresh(now);
            Assert.That(picture.Armadas.Count, Is.EqualTo(1));
            return picture.Armadas[0].AssetKind;
        }

        private static UnitCombatProfileCatalog ShipCatalog()
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
            profiles.Add(UnitTypeId.Ship(ShipType.Venator), new UnitCombatProfile(ShipClass.Capital, 1f, 0f,
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));
            return catalog;
        }

        private sealed class ZoneSource : IReinforcementZoneSource
        {
            public List<ReinforcementZone> Items { get; } = new List<ReinforcementZone>();
            public IReadOnlyList<ReinforcementZone> Zones => Items;
            public float SquadronCaptureWeight => 0.5f;
            public (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner) => default;
        }

        private sealed class ZoneView : IReinforcementZoneComponent
        {
            public Vector3 Center { get; }
            public float Radius => 10f;
            public PlayerId StartingOwner => PlayerId.None;
            public bool IsCapturable => true;
            public float CaptureDuration => 10f;
            public ZoneView(Vector3 center) { Center = center; }
            public void SetVisibility(bool isVisible, bool showCaptureUi) { }
            public void Render(OwnerRelation owner, OwnerRelation capturer, float captureProgress, bool isContested,
                OwnerRelation contestingFirst = OwnerRelation.Neutral, OwnerRelation contestingSecond = OwnerRelation.Neutral) { }
        }
    }
}
