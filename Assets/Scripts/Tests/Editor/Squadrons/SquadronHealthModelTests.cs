using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Squadrons")]
    public sealed class SquadronHealthModelTests
    {
        private const float MEMBER_HULL = 80f;
        private const float MEMBER_SHIELDS = 20f;

        private const int MEMBER_COUNT = 3;

        private DamageMatrixData _matrix;

        [SetUp]
        public void SetUp()
        {
            // Laser: 1x vs fighters and their shields (0.5x is ship shields only). Torpedo: 1x vs fighters, pierces shields.
            _matrix = ScriptableObject.CreateInstance<DamageMatrixData>();
            JsonUtility.FromJsonOverwrite(@"{""damageTypes"":[
                {""damageType"":0,""laser"":true,""damage"":{""fighter"":1.0},""accuracy"":{""fighter"":1.0},""vsShield"":0.5,""shieldPiercing"":false},
                {""damageType"":6,""damage"":{""fighter"":1.0},""accuracy"":{""fighter"":1.0},""vsShield"":1.0,""shieldPiercing"":true}
            ]}", _matrix);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_matrix);
        }

        [Test]
        public void ApplyDamage_ShieldsProtectOnlyTheHitFighter()
        {
            SquadronHealthModel model = CreateModel(out HardPointModel[] members);

            model.ApplyDamage(10f, TestDamageTypes.LASER, 1);

            Assert.That(model.GetMemberShields(1), Is.EqualTo(10f));
            Assert.That(model.GetMemberShields(0), Is.EqualTo(MEMBER_SHIELDS));
            Assert.That(members[1].Health, Is.EqualTo(MEMBER_HULL));
            Assert.That(model.Shields, Is.EqualTo(MEMBER_SHIELDS * MEMBER_COUNT - 10f));
        }

        [Test]
        public void ApplyDamage_ShieldsTakeTheHullClassMultiplierAndCarryTheRestToHull()
        {
            JsonUtility.FromJsonOverwrite(@"{""damageTypes"":[
                {""damageType"":0,""laser"":true,""damage"":{""fighter"":2},""vsShield"":0.5}
            ]}", _matrix);
            SquadronHealthModel model = CreateModel(out HardPointModel[] members);

            model.ApplyDamage(5f, TestDamageTypes.LASER, 1);
            Assert.That(model.GetMemberShields(1), Is.EqualTo(MEMBER_SHIELDS - 10f));
            Assert.That(members[1].Health, Is.EqualTo(MEMBER_HULL));

            model.ApplyDamage(10f, TestDamageTypes.LASER, 1);
            Assert.That(model.GetMemberShields(1), Is.Zero);
            Assert.That(members[1].Health, Is.EqualTo(MEMBER_HULL - 10f));
            Assert.That(_matrix.GetShieldMultiplier(TestDamageTypes.LASER), Is.EqualTo(0.5f));
        }

        [Test]
        public void ApplyDamage_KillsOnlyTheHitFighter()
        {
            SquadronHealthModel model = CreateModel(out HardPointModel[] members);

            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 2);

            Assert.That(members[2].IsDestroyed, Is.True);
            Assert.That(members[0].IsDestroyed, Is.False);
            Assert.That(model.AliveCount, Is.EqualTo(MEMBER_COUNT - 1));
            Assert.That(model.IsDestroyed, Is.False);
            Assert.That(model.Hull, Is.EqualTo(MEMBER_HULL * (MEMBER_COUNT - 1)));
        }

        [Test]
        public void ApplyDamage_DestroysSquadronWithLastFighter()
        {
            SquadronHealthModel model = CreateModel(out _);
            int destroyEvents = 0;
            model.OnDestroy += () => destroyEvents++;

            for (int i = 0; i < MEMBER_COUNT; i++)
            {
                model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, i);
            }

            Assert.That(model.IsDestroyed, Is.True);
            Assert.That(model.HasUnits, Is.False);
            Assert.That(destroyEvents, Is.EqualTo(1));
        }

        [Test]
        public void ApplyDamage_IgnoresHitsOnDeadFighter()
        {
            SquadronHealthModel model = CreateModel(out _);
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 0);
            float hull = model.Hull;

            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 0);

            Assert.That(model.Hull, Is.EqualTo(hull));
        }

        [Test]
        public void RegenerateShields_SkipsDeadFightersAndCapsAtMaximum()
        {
            SquadronHealthModel model = CreateModel(out _);
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 0);
            model.ApplyDamage(20f, TestDamageTypes.LASER, 1);

            model.RegenerateShields(1f);

            Assert.That(model.GetMemberShields(0), Is.EqualTo(0f));
            Assert.That(model.GetMemberShields(1), Is.EqualTo(MEMBER_SHIELDS));
        }

        [Test]
        public void InitializeMembers_AfterDestruction_RestoresLiveSquadron()
        {
            SquadronHealthModel model = CreateModel(out _);
            for (int i = 0; i < MEMBER_COUNT; i++)
            {
                model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, i);
            }

            model.InitializeMembers(CreateMembers());

            Assert.That(model.IsDestroyed, Is.False);
            Assert.That(model.HasUnits, Is.True);
            Assert.That(model.AliveCount, Is.EqualTo(MEMBER_COUNT));
            Assert.That(model.Hull, Is.EqualTo(MEMBER_HULL * MEMBER_COUNT));
            Assert.That(model.Shields, Is.EqualTo(MEMBER_SHIELDS * MEMBER_COUNT));
        }

        [Test]
        public void InitializeMembers_RefreshesModifiersChangedWhileDespawned()
        {
            CombatModifiers modifiers = new CombatModifiers();
            modifiers.SetFleetCommand(true);
            SquadronHealthModel model = new SquadronHealthModel(new TestHealthData(), _matrix, modifiers);
            model.InitializeMembers(CreateMembers());
            for (int i = 0; i < MEMBER_COUNT; i++)
                model.ApplyDamage(MEMBER_HULL * 10f, TestDamageTypes.PROTON_TORPEDO, i);

            modifiers.SetFleetCommand(false);
            model.InitializeMembers(CreateMembers());

            Assert.That(model.Hull, Is.EqualTo(MEMBER_HULL * MEMBER_COUNT));
            Assert.That(model.MaxHull, Is.EqualTo(MEMBER_HULL * MEMBER_COUNT));
            Assert.That(model.Shields, Is.EqualTo(MEMBER_SHIELDS * MEMBER_COUNT));
            Assert.That(model.MaxShields, Is.EqualTo(MEMBER_SHIELDS * MEMBER_COUNT));
        }

        [Test]
        public void InitializeMembers_AfterSuppressedDeath_DoesNotCarrySuppressionIntoRespawn()
        {
            CombatModifiers modifiers = new CombatModifiers();
            SquadronHealthModel model = new SquadronHealthModel(new TestHealthData(), _matrix, modifiers);
            model.InitializeMembers(CreateMembers());
            modifiers.AddShieldSuppression();
            model.SetShieldSuppressed(true);
            for (int i = 0; i < MEMBER_COUNT; i++)
                model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, i);
            modifiers.RemoveShieldSuppression();
            // The health component unsubscribes before the hazard service releases a dead entity.
            model.InitializeMembers(CreateMembers());
            Assert.That(model.IsShieldSuppressed, Is.False);
            Assert.That(model.Shields, Is.EqualTo(MEMBER_SHIELDS * MEMBER_COUNT));
        }

        private static HardPointModel[] CreateMembers()
        {
            HardPointModel[] members = new HardPointModel[MEMBER_COUNT];
            for (int i = 0; i < MEMBER_COUNT; i++)
            {
                members[i] = new HardPointModel(id: i, hardPointType: HardPointType.Any);
            }

            return members;
        }

        [Test]
        public void Restore_AppliesEachFighterAndKeepsDeadFightersDead()
        {
            SquadronHealthModel model = CreateModel(out HardPointModel[] members);

            model.Restore(new[] { 1f, 0.5f, 0f }, new[] { 0.25f, 1f, 1f });

            Assert.That(members[1].Health, Is.EqualTo(MEMBER_HULL * 0.5f));
            Assert.That(members[2].IsDestroyed, Is.True);
            Assert.That(model.GetMemberShields(0), Is.EqualTo(MEMBER_SHIELDS * 0.25f));
            Assert.That(model.GetMemberShields(2), Is.Zero);
            Assert.That(model.AliveCount, Is.EqualTo(2));
            Assert.That(model.GetMemberShieldPercentage(0), Is.EqualTo(0.25f));
        }

        private SquadronHealthModel CreateModel(out HardPointModel[] members)
        {
            members = CreateMembers();
            SquadronHealthModel model = new SquadronHealthModel(new TestHealthData(), _matrix, new CombatModifiers());
            model.InitializeMembers(members);
            return model;
        }

        [Test]
        public void ShieldSuppression_AffectsEveryMemberAndAllowsRecoveryFromZero()
        {
            SquadronHealthModel model = CreateModel(out HardPointModel[] members);
            model.SetShieldSuppressed(true);
            model.RegenerateShields(1f);
            Assert.That(model.Shields, Is.Zero);
            model.ApplyDamage(5f, TestDamageTypes.LASER, 0);
            Assert.That(members[0].Health, Is.LessThan(members[0].MaxHealth));
            model.SetShieldSuppressed(false);
            Assert.That(model.Shields, Is.Zero);
            model.RegenerateShields(0.05f);
            Assert.That(model.GetMemberShields(0), Is.EqualTo(MEMBER_SHIELDS * 0.05f).Within(0.0001f));
            Assert.That(model.GetMemberShields(1), Is.EqualTo(MEMBER_SHIELDS * 0.05f).Within(0.0001f));
        }

        [Test]
        public void LeaderStats_ApplyOnlyToFirstMemberAndSurviveSaveRestore()
        {
            var data = new TestHealthData { LeaderHull = 3200f, LeaderShields = 2400f };
            var model = new SquadronHealthModel(data, _matrix, new CombatModifiers());
            HardPointModel[] members = CreateMembers();
            model.InitializeMembers(members);
            Assert.That(model.MaxHull, Is.EqualTo(3200f + 2f * MEMBER_HULL));
            Assert.That(model.MaxShields, Is.EqualTo(2400f + 2f * MEMBER_SHIELDS));
            Assert.That(members[1].Health, Is.EqualTo(MEMBER_HULL));

            model.Restore(new[] { 0.5f, 1f, 1f }, new[] { 0.25f, 1f, 1f });
            Assert.That(members[0].Health, Is.EqualTo(1600f));
            Assert.That(model.GetMemberShields(0), Is.EqualTo(600f));
            model.RegenerateShields(1f);
            Assert.That(model.GetMemberShields(0), Is.EqualTo(2400f));
            Assert.That(model.GetMemberShields(1), Is.EqualTo(MEMBER_SHIELDS));
        }

        [Test]
        public void RegenerateShields_RestoresTheSameShareOfEachFightersOwnMaximum()
        {
            var data = new TestHealthData { LeaderHull = 3200f, LeaderShields = 2400f };
            var model = new SquadronHealthModel(data, _matrix, new CombatModifiers());
            model.InitializeMembers(CreateMembers());
            model.Restore(new[] { 1f, 1f, 1f }, new[] { 0f, 0f, 0f });

            model.RegenerateShields(0.1f);

            Assert.That(model.GetMemberShieldPercentage(0), Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(model.GetMemberShieldPercentage(1), Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(model.AliveMaxShields, Is.EqualTo(2400f + 2f * MEMBER_SHIELDS));
        }

        [Test]
        public void ProtectedLeader_TakesDamageOnlyAfterEscortsAreLost()
        {
            var data = new TestHealthData { LeaderHull = 3200f, ProtectLeaderUntilEscortsLost = true };
            var model = new SquadronHealthModel(data, _matrix, new CombatModifiers());
            HardPointModel[] members = CreateMembers();
            model.InitializeMembers(members);
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 0);
            Assert.That(members[1].IsDestroyed, Is.True);
            Assert.That(members[0].Health, Is.EqualTo(3200f));
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 0);
            Assert.That(members[2].IsDestroyed, Is.True);
            model.ApplyDamage(100f, TestDamageTypes.PROTON_TORPEDO, 0);
            Assert.That(members[0].Health, Is.EqualTo(3100f));
        }

        [Test]
        public void ReplenishWingmen_RestoresOnlyDeadEscortsWithoutHealingSurvivors()
        {
            SquadronHealthModel model = CreateModel(out HardPointModel[] members);
            model.ApplyDamage(10f, TestDamageTypes.PROTON_TORPEDO, 0);
            model.ApplyDamage(20f, TestDamageTypes.PROTON_TORPEDO, 1);
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 2);
            Assert.That(model.CanReplenishWingmen, Is.True);
            int oldGeneration = members[2].Generation;

            model.ReplenishWingmen();

            Assert.That(members[0].Health, Is.EqualTo(MEMBER_HULL - 10f));
            Assert.That(members[1].Health, Is.EqualTo(MEMBER_HULL - 20f));
            Assert.That(members[2].Health, Is.EqualTo(MEMBER_HULL));
            Assert.That(members[2].Generation, Is.GreaterThan(oldGeneration));
            Assert.That(model.GetMemberShields(2), Is.EqualTo(MEMBER_SHIELDS));
            Assert.That(model.AliveCount, Is.EqualTo(MEMBER_COUNT));
            Assert.That(model.CanReplenishWingmen, Is.False);
        }

        [Test]
        public void ReplenishWingmen_RequiresLivingLeaderAndNeverRevivesDeadSquadron()
        {
            SquadronHealthModel model = CreateModel(out HardPointModel[] members);
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 0);
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 1);
            Assert.That(model.CanReplenishWingmen, Is.False);
            model.ReplenishWingmen();
            Assert.That(members[0].IsDestroyed, Is.True);
            Assert.That(members[1].IsDestroyed, Is.True);
            model.Kill();
            model.ReplenishWingmen();
            Assert.That(model.IsDestroyed, Is.True);
            Assert.That(model.AliveCount, Is.Zero);
        }

        [Test]
        public void ReplenishWingmen_PreservesShieldSuppression()
        {
            SquadronHealthModel model = CreateModel(out _);
            model.ApplyDamage(MEMBER_HULL, TestDamageTypes.PROTON_TORPEDO, 1);
            model.SetShieldSuppressed(true);
            model.ReplenishWingmen();
            Assert.That(model.AliveCount, Is.EqualTo(MEMBER_COUNT));
            Assert.That(model.GetMemberShields(1), Is.Zero);
        }

        private sealed class TestHealthData : ISquadronHealthData
        {
            public ShipClass ShipClass => ShipClass.Fighter;
            public float MemberHull => MEMBER_HULL;
            public float MemberShields => MEMBER_SHIELDS;
            public float LeaderHull { get; set; }
            public float LeaderShields { get; set; }
            public bool ProtectLeaderUntilEscortsLost { get; set; }
            public float ShieldRegenFractionPerSecond => 0.05f;
            public float ShieldRegenerateDelay => 1f;
            public float LaserShieldDamageMultiplier => 1f;
        }
    }
}
