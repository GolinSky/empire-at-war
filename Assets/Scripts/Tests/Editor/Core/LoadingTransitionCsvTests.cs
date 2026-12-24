using System;
using EmpireAtWar.Platform.Diagnostics;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class LoadingTransitionCsvTests
    {
        private const double START = 10d;

        [Test]
        public void EveryCheckpoint_HasItsColumn()
        {
            Assert.That(LoadingTransitionCsv.CHECKPOINT_COLUMNS,
                Has.Length.EqualTo(Enum.GetValues(typeof(LoadingCheckpoint)).Length));
            Assert.That(LoadingTransitionCsv.Header().Split(','), Is.Unique);
        }

        [Test]
        public void StepNotReached_IsEmpty_AndReachedStepIsMillisecondsAfterTheRequest()
        {
            var row = new LoadingTransitionRow(LoadingTransition.MenuToBattle, 2, START, startFrame: 5);
            row.Mark(LoadingCheckpoint.MapLoaded, START + 1.25d);

            Assert.That(Cell(row, "map_loaded_ms"), Is.EqualTo("1250.000"));
            Assert.That(Cell(row, "loading_scene_loaded_ms"), Is.Empty);
            Assert.That(Cell(row, "end_ms"), Is.Empty);
            Assert.That(Cell(row, "completed"), Is.EqualTo("false"));
            Assert.That(Cell(row, "transition"), Is.EqualTo("MenuToBattle"));
            Assert.That(Cell(row, "cycle"), Is.EqualTo("2"));
        }

        [Test]
        public void EndedTransition_IsCompleted()
        {
            var row = new LoadingTransitionRow(LoadingTransition.BattleToMenu, 1, START, startFrame: 5);
            row.End(START + 2d, frame: 90);

            Assert.That(Cell(row, "completed"), Is.EqualTo("true"));
            Assert.That(Cell(row, "end_ms"), Is.EqualTo("2000.000"));
        }

        [Test]
        public void RecorderWithoutSamples_IsUnavailable_AndMeasuredZeroIsZero()
        {
            var row = new LoadingTransitionRow(LoadingTransition.MenuToBattle, 1, START, startFrame: 5);
            row.AddCost(CostIndex("gc_collect_ms"), 0L);
            row.AddCost(CostIndex("read_object_ms"), null);
            row.AddCost(CostIndex("awake_from_load_ms"), 1_500_000L);
            row.AddCost(CostIndex("awake_from_load_ms"), 500_000L);
            row.AddCost(CostIndex("gc_allocated_bytes"), 4096L);

            Assert.That(Cell(row, "gc_collect_ms"), Is.EqualTo("0.000"));
            Assert.That(Cell(row, "read_object_ms"), Is.EqualTo(LoadingTransitionCsv.UNAVAILABLE));
            Assert.That(Cell(row, "awake_from_load_ms"), Is.EqualTo("2.000"));
            Assert.That(Cell(row, "gc_allocated_bytes"), Is.EqualTo("4096"));
        }

        [Test]
        public void Memory_KeepsFirstLastAndHighestSample()
        {
            const long MEGABYTE = 1024L * 1024L;
            var row = new LoadingTransitionRow(LoadingTransition.MenuToBattle, 1, START, startFrame: 5);
            row.AddMemory(0, 10L * MEGABYTE);
            row.AddMemory(0, 30L * MEGABYTE);
            row.AddMemory(0, 20L * MEGABYTE);

            string column = LoadingBuiltinRecorders.MEMORY[0].Column;
            Assert.That(Cell(row, column + "_before_mb"), Is.EqualTo("10.000"));
            Assert.That(Cell(row, column + "_after_mb"), Is.EqualTo("20.000"));
            Assert.That(Cell(row, column + "_peak_mb"), Is.EqualTo("30.000"));
            Assert.That(Cell(row, LoadingBuiltinRecorders.MEMORY[1].Column + "_peak_mb"),
                Is.EqualTo(LoadingTransitionCsv.UNAVAILABLE));
        }

        [Test]
        public void Frames_CountTheSlowOnesAndKeepTheLongest()
        {
            var row = new LoadingTransitionRow(LoadingTransition.BattleReveal, 1, START, startFrame: 5);
            row.AddFrame(LoadingTransitionRow.SLOW_FRAME_MS, START + 0.1d);
            row.AddFrame(50d, START + 0.2d);
            row.AddFrame(40d, START + 0.3d);

            Assert.That(Cell(row, "frames_over_33ms"), Is.EqualTo("2"));
            Assert.That(Cell(row, "longest_frame_ms"), Is.EqualTo("50.000"));
            Assert.That(Cell(row, "longest_frame_at_ms"), Is.EqualTo("200.000"));
        }

        private static int CostIndex(string column) =>
            Array.FindIndex(LoadingBuiltinRecorders.COSTS, cost => cost.Column == column);

        private static string Cell(LoadingTransitionRow row, string column)
        {
            string[] columns = LoadingTransitionCsv.Header().Split(',');
            string[] cells = LoadingTransitionCsv.Format("run", row).Split(',');
            Assert.That(cells, Has.Length.EqualTo(columns.Length));
            Assert.That(columns, Has.Member(column));
            return cells[Array.IndexOf(columns, column)];
        }
    }
}
