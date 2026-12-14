"""Regression coverage for the hull-box overlap audit and its cause split."""
import pathlib
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import ship_hull_overlap  # noqa: E402

# shipType -> (half length, half width, hull bottom, hull top)
HULLS = {"Long": (50.0, 10.0, -5.0, 5.0), "Low": (50.0, 10.0, -105.0, -95.0)}


def row(time, entity, x, z=0.0, heading=0.0, moving=True, destination=(0.0, 1000.0), ship="Long", kind="sample",
        player="Player0", reason=""):
    return {"timeScaledSinceStartup": str(time), "entityId": str(entity), "shipType": ship, "x": str(x),
            "z": str(z), "y": "0", "heading": str(heading), "moving": "1" if moving else "0", "player": player,
            "kind": kind, "order": "AttackMove", "reason": reason,
            "movement": "Moving;0;0;0;0;%s;%s;10.0" % destination}


def ship(entity, x, seconds=10, **values):
    """One ship holding its state for <seconds>, a row every 5 s."""
    return [row(time, entity, x, **values) for time in range(0, seconds + 1, 5)]


def hold(time, ship_id, x, z, reason):
    return {"time": str(time), "shipId": str(ship_id), "x": str(x), "z": str(z), "reason": reason}


class ShipHullOverlapTests(unittest.TestCase):
    def test_long_hulls_side_by_side_are_apart_and_nose_to_tail_overlap(self):
        beside = ship_hull_overlap.analyse(ship(1, 0.0) + ship(2, 25.0), HULLS)
        self.assertEqual(beside["pairSeconds"], 0, "25 apart across 10-wide half hulls: the circles would overlap")
        in_line = ship_hull_overlap.analyse(ship(1, 0.0) + ship(2, 0.0, z=90.0, destination=(0.0, 2000.0)), HULLS)
        self.assertEqual(in_line["pairSeconds"], 11)
        self.assertEqual(in_line["episodes"], 1)

    def test_heading_turns_the_box(self):
        crossed = ship_hull_overlap.analyse(ship(1, 0.0) + ship(2, 40.0, heading=90.0), HULLS)
        self.assertEqual(crossed["pairSeconds"], 11, "a hull lying across reaches 50 along x")

    def test_other_height_span_does_not_overlap(self):
        result = ship_hull_overlap.analyse(ship(1, 0.0) + ship(2, 0.0, ship="Low"), HULLS)
        self.assertEqual(result["pairSeconds"], 0)

    def test_same_destination_is_its_own_cause(self):
        result = ship_hull_overlap.analyse(ship(1, 0.0) + ship(2, 5.0), HULLS)
        self.assertEqual(result["causes"]["sameDestination"]["share"], 100.0)

    def test_standing_hull_named_by_the_planner_is_split_by_order(self):
        standing = ship(1, 0.0, z=60.0, moving=False)
        mover = ship(2, 0.0, destination=(0.0, 900.0))
        holds = [hold(3.0, 1, 0.0, 0.0, "exhausted 0f")]
        other_order = ship_hull_overlap.analyse(standing + mover, HULLS, holds)
        self.assertEqual(other_order["causes"]["standingHull"]["share"], 100.0)
        self.assertEqual(other_order["planner"]["standingHullEventsOverlapped"], 100.0)

        issued = [row(0, 1, 0.0, z=60.0, moving=False, kind="issued"), row(0, 2, 0.0, kind="issued")]
        mates = ship_hull_overlap.analyse(standing + mover + issued, HULLS, holds)
        self.assertEqual(mates["causes"]["standingMate"]["share"], 100.0)

    def test_pair_the_planner_never_named_is_flying_mates_or_other(self):
        pair = ship(1, 0.0, destination=(0.0, 900.0)) + ship(2, 0.0, z=60.0, destination=(300.0, 900.0))
        self.assertEqual(ship_hull_overlap.analyse(pair, HULLS)["causes"]["other"]["share"], 100.0)
        issued = [row(0, 1, 0.0, destination=(0.0, 900.0), kind="issued"),
                  row(0, 2, 0.0, z=60.0, destination=(300.0, 900.0), kind="issued")]
        result = ship_hull_overlap.analyse(pair + issued, HULLS)
        self.assertEqual(result["causes"]["flyingMates"]["share"], 100.0)

    def test_hold_log_clock_is_matched_by_position(self):
        mover = [row(time, 1, 0.0, z=10.0 * time, destination=(0.0, 5000.0)) for time in range(100, 131, 5)]
        grid = ship_hull_overlap.ship_seconds(ship_hull_overlap.read_ships(mover, HULLS))
        holds = ship_hull_overlap.read_holds([hold(70.0, 0, 0.0, 1100.0, "exhausted 3m")])
        self.assertEqual(ship_hull_overlap.clock_offset(holds, grid), 40.0)

    def test_rebuild_note_of_a_plan_after_a_no_timing_row_is_counted(self):
        # 20 units per second: the hold row at (0, 60) matches second 3 only, so the two clocks agree.
        mover = [row(time, 2, 0.0, z=20.0 * time, destination=(0.0, 900.0)) for time in (0, 5, 10)]
        plan = [row(3.2, 2, 0.0, z=64.0, destination=(0.0, 900.0), kind="plan",
                    reason="plan dest=(0,900) preserve=1 detour=none ships=1/40/0/none;long=0;refused=0;build=4;hit=2;deep=0")]
        result = ship_hull_overlap.analyse(mover + plan, HULLS, [hold(3.0, 1, 0.0, 60.0, "exhausted 0f")])
        self.assertEqual(result["planner"]["rebuildsAfterNoTiming"], 1)
        self.assertEqual(result["rebuildNotes"]["outcomes"], {"none": 1})
        self.assertEqual(result["rebuildNotes"]["dropped"]["build"], 4)

    def test_shipped_ship_data_has_hull_boxes(self):
        hulls = ship_hull_overlap.load_hulls()
        self.assertTrue(hulls)
        for half_length, half_width, bottom, top in hulls.values():
            self.assertGreater(half_length, 0.0)
            self.assertGreater(half_width, 0.0)
            self.assertLess(bottom, top)


if __name__ == "__main__":
    unittest.main()
