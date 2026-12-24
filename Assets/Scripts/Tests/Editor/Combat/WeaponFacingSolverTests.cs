using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class WeaponFacingSolverTests
    {
        [Test]
        public void MainBatteryTakesPriorityOverHigherDpsSecondaries()
        {
            WeaponFacingSolver solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -50f, -30f, 1, mainBattery: true);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 30f, 50f, 100, mainBattery: false);

            Assert.That(solver.FindTurn(), Is.EqualTo(30f).Within(2f));
        }

        [Test]
        public void OutOfReachMainBatteryFallsBackToReachableSecondary()
        {
            WeaponFacingSolver solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            solver.AddMount(Vector3.zero, Quaternion.identity, 90f, -50f, -30f, 100, mainBattery: true);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 30f, 50f, 1, mainBattery: false);

            Assert.That(solver.FindTurn(), Is.EqualTo(-30f).Within(2f));
        }

        [Test]
        public void RotatingAnOffsetMountCanBringANearbyHardpointIntoRange()
        {
            WeaponFacingSolver solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            solver.AddTarget(Vector3.right * 150f);
            solver.AddMount(Vector3.left * 80f, Quaternion.identity, 30f, -180f, 180f, 1, mainBattery: true);

            Assert.That(solver.FindTurn(), Is.InRange(74f, 90f));
        }

        [Test]
        public void CurrentHeadingIsStableInsideBestMainBatterySector()
        {
            WeaponFacingSolver solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -10f, 70f, 1, mainBattery: true);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -60f, -40f, 100, mainBattery: false);

            Assert.That(solver.FindTurn(), Is.Zero);
        }

        [TestCase(1)]
        [TestCase(9)]
        public void CombatFacingTurnsIntoForwardFireInsteadOfChoosingAnAftBattery(int copies)
        {
            using var solver = new WeaponFacingSolver();
            for (int i = 0; i < copies; i++) solver.AddTarget(Vector3.back * 100f);
            for (int i = 0; i < copies; i++)
                solver.AddMount(Vector3.back * 80f, Quaternion.identity, 30f, -180f, 180f, 100, mainBattery: true);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -20f, 20f, 1, mainBattery: false);

            float turn = solver.FindTurn(out int score, targetBearing: 180f);

            Assert.That(score, Is.EqualTo(1));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(turn, 180f)), Is.LessThanOrEqualTo(20f));
        }

        [Test]
        public void CombatFacingPointsBowAtTheTargetWhenNoForwardMountCanFire()
        {
            var solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.back * 100f);
            solver.AddMount(Vector3.back * 80f, Quaternion.identity, 30f, -180f, 180f, 1, mainBattery: true);

            Assert.That(solver.FindTurn(out int score, targetBearing: 180f), Is.EqualTo(180f));
            Assert.That(score, Is.Zero);
        }

        [Test]
        public void CombatFacingKeepsBowOnWhenAftMainsOnlyReachAbeam()
        {
            // Star Destroyer layout: one main battery per flank, aft of the pivot, arcs covering one side plus the bow.
            var solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            solver.AddMount(new Vector3(20f, 0f, -40f), Quaternion.identity, 130f, -15f, 170f, 1, mainBattery: true);
            solver.AddMount(new Vector3(-20f, 0f, -40f), Quaternion.identity, 130f, -170f, 15f, 1, mainBattery: true);

            float turn = solver.FindTurn(out int score, targetBearing: 0f);

            Assert.That(Mathf.Abs(turn), Is.LessThanOrEqualTo(WeaponFacingSolver.MAIN_BATTERY_SECTOR_DEGREES),
                "A broadside turn brings one flank into range but silences the other.");
            Assert.That(score, Is.Zero);
        }

        [TestCase(1, false)]
        [TestCase(5, true)]
        public void SmallTurnNeedsAScoreMarginOverAHeadingThatAlreadyFires(int narrowWeight, bool turns)
        {
            var solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -180f, 180f, 10, mainBattery: true);
            // Reaches the target only after a turn of a few degrees.
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 4f, 8f, narrowWeight, mainBattery: true);

            float turn = solver.FindTurn(out int score);

            if (turns)
            {
                Assert.That(turn, Is.Not.Zero);
                Assert.That(Mathf.Abs(turn), Is.LessThanOrEqualTo(WeaponFacingSolver.FACING_DEAD_ZONE_DEGREES));
                Assert.That(score, Is.EqualTo(10 + narrowWeight));
            }
            else
            {
                Assert.That(turn, Is.Zero, "A marginal gain keeps the current heading.");
                Assert.That(score, Is.EqualTo(10));
            }
        }

        // 1 copy → managed sweep; 9 copies → 162 pairs → Burst sweep.
        [TestCase(1)]
        [TestCase(9)]
        public void EqualBroadsidesKeepThePreviouslySolvedSide(int copies)
        {
            using var solver = new WeaponFacingSolver();
            AddMirroredBroadsides(solver, copies, starboardWeight: 1, portWeight: 1);
            float free = solver.FindTurn(out int freeScore);
            Assume.That(freeScore, Is.GreaterThan(0));

            float preferred = -Mathf.Sign(free) * 90f;
            float turn = solver.FindTurn(out int score, preferredTurn: preferred);

            Assert.That(turn, Is.EqualTo(preferred), "An equal other broadside is no reason to swing the hull.");
            Assert.That(score, Is.EqualTo(freeScore));
        }

        [Test]
        public void ClearlyBetterBroadsideReplacesThePreviouslySolvedSide()
        {
            using var solver = new WeaponFacingSolver();
            AddMirroredBroadsides(solver, 1, starboardWeight: 1, portWeight: 10);

            float turn = solver.FindTurn(out int score, preferredTurn: -90f);

            Assert.That(turn, Is.InRange(80f, 100f));
            Assert.That(score, Is.EqualTo(10));
        }

        [Test]
        public void PreviouslySolvedFacingThatNoLongerFiresIsDropped()
        {
            using var solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            // Only the starboard battery: it bears with the hull turned left (target abeam to starboard).
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 80f, 100f, 1, mainBattery: false);

            float turn = solver.FindTurn(out int score, preferredTurn: 90f);

            Assert.That(turn, Is.InRange(-100f, -80f));
            Assert.That(score, Is.EqualTo(1));
        }

        [Test]
        public void PreviouslySolvedFacingOutsideTheMainBatterySectorIsDropped()
        {
            using var solver = new WeaponFacingSolver();
            solver.AddTarget(Vector3.forward * 100f);
            solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -180f, 180f, 1, mainBattery: true);

            float turn = solver.FindTurn(out int score, targetBearing: 0f, preferredTurn: 60f);

            Assert.That(Mathf.Abs(turn), Is.LessThanOrEqualTo(WeaponFacingSolver.MAIN_BATTERY_SECTOR_DEGREES),
                "Main batteries keep the bow on the target.");
            Assert.That(score, Is.EqualTo(1));
        }

        // 1 copy → managed sweep; 9 copies → 243 pairs → Burst sweep.
        [TestCase(1)]
        [TestCase(9)]
        public void WeakPreviousFacingAtTheEdgeOfReachGivesWayToTheStrongSide(int copies)
        {
            using var solver = new WeaponFacingSolver();
            for (int i = 0; i < copies; i++)
            {
                solver.AddTarget(Vector3.forward * 100f);
            }
            for (int i = 0; i < copies; i++)
            {
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -100f, -80f, 5, mainBattery: false);
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 80f, 100f, 30, mainBattery: false);
                // Passes the reach filter but never fires while the target stays inside the secondary sector.
                solver.AddMount(Vector3.back * 200f, Quaternion.identity, 110f, -180f, 180f, 265, mainBattery: false);
            }

            float turn = solver.FindTurn(out int score, targetBearing: 0f, preferredTurn: 85f);

            Assert.That(turn, Is.InRange(-100f, -80f), "The port gun alone is no reason to keep the facing.");
            Assert.That(score, Is.EqualTo(30 * copies));
        }

        [TestCase(1, false)]
        [TestCase(1, true)]
        [TestCase(9, false)]
        [TestCase(9, true)]
        public void BroadsideSwingIsMeasuredAgainstTheBestScore(int copies, bool clearlyBetter)
        {
            const int BEST_WEIGHT = 100;
            int margin = Margin(BEST_WEIGHT);
            Assume.That(Margin(BEST_WEIGHT * copies), Is.EqualTo(margin * copies));
            // Better by the full margin swings; better by one less keeps the side.
            int previousWeight = BEST_WEIGHT - margin + (clearlyBetter ? 0 : 1);
            using var solver = new WeaponFacingSolver();
            AddMirroredBroadsides(solver, copies, starboardWeight: previousWeight, portWeight: BEST_WEIGHT);

            float turn = solver.FindTurn(out int score, preferredTurn: -90f);

            if (clearlyBetter)
            {
                Assert.That(turn, Is.InRange(80f, 100f));
                Assert.That(score, Is.EqualTo(BEST_WEIGHT * copies));
            }
            else
            {
                Assert.That(turn, Is.EqualTo(-90f));
                Assert.That(score, Is.EqualTo(previousWeight * copies));
            }
        }

        [TestCase(1)]
        [TestCase(9)]
        public void PreviousFacingJustOutsideTheSectorReAimsOnTheSameSide(int copies)
        {
            using var solver = new WeaponFacingSolver();
            for (int i = 0; i < copies; i++)
            {
                solver.AddTarget(Vector3.forward * 100f);
            }
            for (int i = 0; i < copies; i++)
            {
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -135f, -45f, 100, mainBattery: false);
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 45f, 135f, 101, mainBattery: false);
            }
            // 2° outside the 90° secondary sector.
            const float PREFERRED = 92f;

            float turn = solver.FindTurn(out int score, targetBearing: 0f, preferredTurn: PREFERRED);

            Assert.That(turn, Is.GreaterThan(0f), "A 1-weight gain is no reason to swing to the other broadside.");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(turn, PREFERRED)),
                Is.LessThanOrEqualTo(WeaponFacingSolver.PREFERRED_REAIM_DEGREES));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, turn)), Is.LessThanOrEqualTo(90f));
            Assert.That(score, Is.EqualTo(100 * copies));
        }

        [TestCase(1, true)]
        [TestCase(9, true)]
        [TestCase(1, false)]
        [TestCase(9, false)]
        public void ExtraGunAtItsRangeLineDoesNotSwingTheHull(int copies, bool atRangeLine)
        {
            const float TARGET_DISTANCE = 100f;
            const int SIDE_WEIGHT = 10;
            const int EXTRA_WEIGHT = 5;
            // Halfway between the shortened swing range and the full range, or well inside range.
            float extraRange = atRangeLine
                ? TARGET_DISTANCE * 2f / (1f + WeaponFacingSolver.FACING_SWING_RANGE_FACTOR)
                : TARGET_DISTANCE * 1.5f;
            Assume.That(EXTRA_WEIGHT * copies, Is.GreaterThanOrEqualTo(Margin((SIDE_WEIGHT + EXTRA_WEIGHT) * copies)),
                "Without the shortened range the extra gun alone would swing the hull.");
            using var solver = new WeaponFacingSolver();
            for (int i = 0; i < copies; i++)
            {
                solver.AddTarget(Vector3.forward * TARGET_DISTANCE);
            }
            for (int i = 0; i < copies; i++)
            {
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 80f, 100f, SIDE_WEIGHT, mainBattery: false);
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -100f, -80f, SIDE_WEIGHT, mainBattery: false);
                solver.AddMount(Vector3.zero, Quaternion.identity, extraRange, -100f, -80f, EXTRA_WEIGHT,
                    mainBattery: false);
            }

            float turn = solver.FindTurn(out int score, preferredTurn: -90f);

            if (atRangeLine)
            {
                Assert.That(turn, Is.EqualTo(-90f), "A gun at its range line must not swing the hull.");
                Assert.That(score, Is.EqualTo(SIDE_WEIGHT * copies));
            }
            else
            {
                Assert.That(turn, Is.InRange(80f, 100f));
                Assert.That(score, Is.EqualTo((SIDE_WEIGHT + EXTRA_WEIGHT) * copies));
            }
        }

        [Test]
        public void LastSolveDescriptionNamesThePassAndThePick()
        {
            using var solver = new WeaponFacingSolver();
            AddMirroredBroadsides(solver, 1, starboardWeight: 1, portWeight: 10);

            solver.FindTurn(out _);
            Assert.That(solver.DescribeLastSolve(), Does.Contain("pass=secondary").And.Contain("pick=best"));

            solver.FindTurn(out _, preferredTurn: -90f);
            Assert.That(solver.DescribeLastSolve(), Does.Contain("pick=swing"),
                "The weak previous side loses to the strong one.");

            solver.FindTurn(out _, preferredTurn: 90f);
            Assert.That(solver.DescribeLastSolve(), Does.Contain("pick=kept"),
                "The strong previous side is kept.");
        }

        private static int Margin(int bestScore) =>
            Mathf.Max(1, Mathf.CeilToInt(bestScore * WeaponFacingSolver.FACING_SCORE_MARGIN));

        // Starboard arc 80..100° bears after a left turn of 80–100°; port arc -100..-80° after a right turn.
        private static void AddMirroredBroadsides(WeaponFacingSolver solver, int copies, int starboardWeight,
            int portWeight)
        {
            for (int i = 0; i < copies; i++) solver.AddTarget(Vector3.forward * (100f + i));
            for (int i = 0; i < copies; i++)
            {
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, 80f, 100f, starboardWeight,
                    mainBattery: false);
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -100f, -80f, portWeight,
                    mainBattery: false);
            }
        }

        [TestCase(257)]
        [TestCase(1031)]
        public void SeededLayoutsPreserveReferenceTurnAndScore(int seed)
        {
            var random = new System.Random(seed);
            using var solver = new WeaponFacingSolver();
            for (int layout = 0; layout < 80; layout++)
            {
                solver.Clear();
                var targets = new Vector3[1 + random.Next(10)];
                for (int i = 0; i < targets.Length; i++)
                {
                    targets[i] = new Vector3(random.Next(-220, 221), random.Next(-55, 56),
                        random.Next(-220, 221));
                    solver.AddTarget(targets[i]);
                }

                var mounts = new (Vector3 Offset, Quaternion Parent, float Range, float MinYaw,
                    float MaxYaw, int Weight, bool Main)[1 + random.Next(12)];
                for (int i = 0; i < mounts.Length; i++)
                {
                    bool fullCircle = i % 5 == 0;
                    float minYaw = fullCircle ? -180f : random.Next(-180, 161);
                    float maxYaw = fullCircle ? 180f : random.Next((int)minYaw + 1, 181);
                    Vector3 offset = new Vector3(random.Next(-70, 71), random.Next(-20, 21), random.Next(-70, 71));
                    Quaternion parent = Quaternion.Euler(i % 2 == 0 ? 0 : random.Next(-85, 86),
                        random.Next(-180, 181), i % 2 == 0 ? 0 : random.Next(-180, 181));
                    mounts[i] = (offset, parent, random.Next(0, 350), minYaw, maxYaw, random.Next(1, 10),
                        layout % 4 != 0 && i % 3 != 0);
                    var mount = mounts[i];
                    solver.AddMount(mount.Offset, mount.Parent, mount.Range, mount.MinYaw, mount.MaxYaw,
                        mount.Weight, mount.Main);
                }

                float expected = FindReferenceTurn(targets, mounts, true, out int expectedScore);
                if (expectedScore == 0)
                    expected = FindReferenceTurn(targets, mounts, false, out expectedScore);

                float turn = solver.FindTurn(out int score);
                Assert.That(score, Is.EqualTo(expectedScore), $"Score on layout {layout}");
                Assert.That(turn, Is.EqualTo(expected), $"Turn on layout {layout}");
            }
        }

        [Test]
        public void ReusedBurstBuffersMatchAFreshSolverAfterASectorLimitedSolve()
        {
            // 9 targets × 9 mounts = 81 pairs → Burst sweep. The free first solve scores a full broadside about
            // 80° away; the bow-limited second solve skips that heading and must not read its old score.
            using var reused = new WeaponFacingSolver();
            AddAbeamTargetsAndBowMounts(reused);
            reused.FindTurn(out int firstScore);
            Assume.That(firstScore, Is.GreaterThan(0), "The first solve must leave a scored heading behind.");
            reused.Clear();
            AddAbeamTargetsAndBowMounts(reused);
            float reusedTurn = reused.FindTurn(out int reusedScore, targetBearing: 0f);

            using var fresh = new WeaponFacingSolver();
            AddAbeamTargetsAndBowMounts(fresh);
            float freshTurn = fresh.FindTurn(out int freshScore, targetBearing: 0f);

            Assert.That(reusedScore, Is.EqualTo(freshScore));
            Assert.That(reusedTurn, Is.EqualTo(freshTurn));
        }

        private static void AddAbeamTargetsAndBowMounts(WeaponFacingSolver solver)
        {
            for (int i = 0; i < 9; i++) solver.AddTarget(Vector3.right * (100f + i));
            for (int i = 0; i < 9; i++)
                solver.AddMount(Vector3.zero, Quaternion.identity, 150f, -10f, 10f, 1, mainBattery: true);
        }

        [TestCase(0f, 0f, 100f, 0f, 0f)]
        [TestCase(90f, 0f, 100f, -5f, 5f)]
        [TestCase(32f, 44f, 100f, 179f, 180f)]
        [TestCase(32f, 44f, 99.99999f, -180f, -179f)]
        public void ReferenceParityAtYawAndRangeBoundaries(float pitch, float roll, float range,
            float minYaw, float maxYaw)
        {
            var solver = new WeaponFacingSolver();
            var targets = new[] { new Vector3(0f, 25f, 100f), new Vector3(0f, 25f, 0f) };
            Quaternion parent = Quaternion.Euler(pitch, 0f, roll);
            var mounts = new[] { (Vector3.zero, parent, range, minYaw, maxYaw, 1, true) };
            foreach (Vector3 target in targets) solver.AddTarget(target);
            solver.AddMount(Vector3.zero, parent, range, minYaw, maxYaw, 1, mainBattery: true);

            float expectedTurn = FindReferenceTurn(targets, mounts, true, out int expectedScore);
            float turn = solver.FindTurn(out int score);
            Assert.That(score, Is.EqualTo(expectedScore));
            Assert.That(turn, Is.EqualTo(expectedTurn));
        }

        private static float FindReferenceTurn(Vector3[] targets,
            (Vector3 Offset, Quaternion Parent, float Range, float MinYaw, float MaxYaw, int Weight, bool Main)[] mounts,
            bool main, out int bestScore)
        {
            bestScore = 0;
            float bestTurn = 0f;
            int currentScore = 0;
            int maximumScore = 0;
            foreach (var mount in mounts)
            {
                if (mount.Main != main) continue;
                foreach (Vector3 offset in targets)
                {
                    if (Mathf.Abs(new Vector2(offset.x, offset.z).magnitude -
                                  new Vector2(mount.Offset.x, mount.Offset.z).magnitude) > mount.Range) continue;
                    maximumScore += mount.Weight;
                    break;
                }
            }

            for (int step = 0; step < 180; step++)
            {
                int turn = (step + 1) / 2 * 2 * (step % 2 == 0 ? -1 : 1);
                Quaternion rotation = Quaternion.AngleAxis(-turn, Vector3.up);
                int score = 0;
                foreach (var mount in mounts)
                {
                    if (mount.Main != main) continue;
                    foreach (Vector3 offset in targets)
                    {
                        if (Mathf.Abs(new Vector2(offset.x, offset.z).magnitude -
                                      new Vector2(mount.Offset.x, mount.Offset.z).magnitude) > mount.Range)
                            continue;
                        Vector3 target = rotation * offset;
                        Vector3 direction = target - mount.Offset;
                        if (direction.x * direction.x + direction.z * direction.z > mount.Range * mount.Range)
                            continue;
                        if ((mount.MinYaw > -180f || mount.MaxYaw < 180f) &&
                            !WeaponTargetSelector.TryCalculateAim(target, mount.Offset, mount.Parent, mount.Range,
                                mount.MinYaw, mount.MaxYaw, out _, out _))
                            continue;
                        score += mount.Weight;
                        break;
                    }
                }
                if (step == 0) currentScore = score;
                if (score <= bestScore) continue;
                bestScore = score;
                bestTurn = turn;
            }

            // Dead zone: a small turn must add the score margin over a heading that already fires.
            if (bestTurn != 0f && Mathf.Abs(bestTurn) <= WeaponFacingSolver.FACING_DEAD_ZONE_DEGREES &&
                currentScore > 0 && bestScore - currentScore <
                Mathf.Max(1, Mathf.CeilToInt(maximumScore * WeaponFacingSolver.FACING_SCORE_MARGIN)))
            {
                bestScore = currentScore;
                bestTurn = 0f;
            }
            return bestTurn;
        }

        [Test]
        public void DisabledDestroyedAndTargetIneligibleMountsCannotInfluenceFacing()
        {
            GameObject mountObject = new GameObject("Facing mount");
            try
            {
                WeaponHardPoint mount = mountObject.AddComponent<WeaponHardPoint>();
                WeaponProfile profile = new WeaponProfile(TestWeapons.LASER, "Laser", TestWeaponFamilies.LASER,
                    TestDamageTypes.LASER, 10f, 1, 0f, 1f, 100f, true, false, null, 0f,
                    Color.white, Vector3.one, false, false, default, default, 0f);
                typeof(WeaponHardPoint).GetField("_profile",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(mount, profile);
                CombatModifiers modifiers = new CombatModifiers();

                Assert.That(mount.CanContributeToFacing(ShipClass.Capital, modifiers), Is.False);
                Assert.That(mount.CanContributeToFacing(ShipClass.Fighter, modifiers), Is.True);

                modifiers.SetMainBatteries(true, 1f);
                Assert.That(mount.CanContributeToFacing(ShipClass.Fighter, modifiers), Is.False);

                SerializedObject serialized = new SerializedObject(mount);
                serialized.FindProperty("mainBattery").boolValue = true;
                serialized.FindProperty("spawnDestroyedExplosion").boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(mount.CanContributeToFacing(ShipClass.Fighter, modifiers), Is.True);

                mount.UpdateData(0f);
                Assert.That(mount.CanContributeToFacing(ShipClass.Fighter, modifiers), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(mountObject);
            }
        }
    }
}
