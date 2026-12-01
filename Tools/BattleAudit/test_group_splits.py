"""Regression coverage for group split detection from plan telemetry."""
import csv
import pathlib
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import group_splits  # noqa: E402


def plan_row(entity, x, z, dest, detour, group, player="Player0"):
    row = [""] * 34
    row[2], row[3], row[4], row[10], row[11], row[29] = "plan", player, str(entity), str(x), str(z), "ISD"
    corner = "none" if detour is None else f"({detour[0]},{detour[1]})"
    row[26] = f"plan dest=({dest[0]},{dest[1]}) hop=1 route=1 start=none detour={corner} group={group}"
    return row


class GroupSplitTests(unittest.TestCase):
    def run_report(self, rows):
        with tempfile.TemporaryDirectory() as directory:
            path = pathlib.Path(directory) / "orders.csv"
            with path.open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream)
                writer.writerow(["header"] * 34)
                writer.writerows(rows)
            return group_splits.report(str(path), 1500.0)

    def test_ships_passing_one_obstacle_on_opposite_sides_are_a_split(self):
        summary = self.run_report([
            plan_row(1, 0, -50, (0, 1000), (-100, 500), "7.1"),
            plan_row(2, 0, 50, (0, 1000), (100, 500), "7.1")])
        self.assertIn("split groups (same obstacle, opposite sides): 1", summary)

    def test_same_side_or_far_apart_corners_are_not_a_split(self):
        summary = self.run_report([
            plan_row(1, 0, 0, (0, 1000), (-100, 500), "7.1"),
            plan_row(2, 50, 0, (50, 1000), (-50, 500), "7.1"),
            plan_row(3, 0, 0, (0, 9000), (-100, 500), "8.1"),
            plan_row(4, 0, 0, (0, 9000), (100, 6000), "8.1")])
        self.assertIn("split groups (same obstacle, opposite sides): 0", summary)

    def test_only_the_first_detoured_plan_per_ship_counts(self):
        summary = self.run_report([
            plan_row(1, 0, 0, (0, 1000), (-100, 500), "7.1"),
            plan_row(2, 0, 0, (0, 1000), (-100, 500), "7.1"),
            plan_row(2, 0, 0, (0, 1000), (100, 500), "7.1")])
        self.assertIn("split groups (same obstacle, opposite sides): 0", summary)


if __name__ == "__main__":
    unittest.main()
