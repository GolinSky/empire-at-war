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


def contact(time, shipA="1", shipB="2", **values):
    """One _avoidance_contacts.csv row: two flying ships of no group, same heading, unless values say otherwise."""
    result = {"time": str(time), "shipA": shipA, "shipB": shipB, "headingA": "0", "headingB": "0", "stateA": "Free",
              "stateB": "Free", "groupA": "0", "groupB": "0", "laneA": "0", "laneB": "0"}
    result.update(values)
    return result


def height(time, ship_id, outcome, side="none", shift=0.0, lead=0.0, seconds=0.0):
    """One _avoidance_height.csv row; partner -1 (the block reads no partner)."""
    return {"time": str(time), "orderTime": str(time), "shipId": str(ship_id), "entityId": str(100 + ship_id),
            "partnerId": "-1", "partnerEntityId": "-1", "side": side, "shift": str(shift), "lead": str(lead),
            "outcome": outcome, "seconds": str(seconds)}


def contacts(times):
    return ship_hull_overlap.analyse([], HULLS, contact_rows=[contact(time) for time in times])["contacts"]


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

    def test_exact_ids_and_clock_replace_the_position_match(self):
        standing = ship(1, 0.0, z=60.0, moving=False)
        mover = ship(2, 0.0, destination=(0.0, 900.0))
        # Planner ids 7 (entity 2) and 9 (entity 1), planner clock 100 s behind: position matching cannot know either.
        ships_file = [{"time": "100", "orderTime": "0", "shipId": "7", "entityId": "2"},
                      {"time": "100", "orderTime": "0", "shipId": "9", "entityId": "1"}]
        holds = [hold(103.0, 7, 500.0, 500.0, "exhausted 9f")]
        result = ship_hull_overlap.analyse(standing + mover, HULLS, holds, ships_file)
        self.assertEqual(result["planner"]["idSource"], "ships")
        self.assertEqual(result["planner"]["clockOffset"], -100.0)
        self.assertEqual(result["causes"]["standingHull"]["share"], 100.0)

        new_columns = [dict(holds[0], orderTime="3.0", entityId="2"),
                       dict(hold(103.0, 9, 500.0, 500.0, "exhausted 7m"), orderTime="3.0", entityId="1")]
        from_holds = ship_hull_overlap.analyse(standing + mover, HULLS, new_columns)
        self.assertEqual(from_holds["planner"]["idSource"], "holds")
        self.assertEqual(from_holds["causes"]["standingHull"]["share"], 100.0)

        old = ship_hull_overlap.analyse(standing + mover, HULLS, [hold(3.0, 1, 0.0, 0.0, "exhausted 0f")])
        self.assertEqual(old["planner"]["idSource"], "position")
        self.assertNotIn("contacts", old)

    def test_contacts_give_pair_seconds_and_episodes_by_gap_rule(self):
        # One pair: ticks 0.0-0.8 (5 ticks), a 1.0 s gap (one episode), then a 3.0 s gap (new episode) of 2 ticks.
        times = [0.0, 0.2, 0.4, 0.6, 0.8, 1.8, 4.8, 5.0]
        block = contacts(times)
        self.assertEqual(block["tickSeconds"], 0.2)
        self.assertEqual(block["pairSeconds"], 1.6)
        self.assertEqual(block["pairs"], 1)
        self.assertEqual(block["episodes"], 2)
        self.assertEqual(block["episodeSeconds"]["max"], 1.2)
        self.assertEqual(block["shortEpisodes"], {"episodeShare": 100.0, "pairSecondsShare": 100.0})

    def test_contact_states_relations_and_headings_split_pair_seconds(self):
        rows = [contact(0.0, stateA="Free", stateB="Blocked", groupA="4", groupB="4", laneA="1", laneB="1"),
                contact(0.2, stateA="Free", stateB="Standing", groupA="4", groupB="4"),
                contact(0.4, stateA="Standing", stateB="Standing"),
                contact(0.6, stateA="Rerouted", stateB="Delayed", headingB="100"),
                contact(0.8, stateA="Free", stateB="Free", headingB="170")]
        block = ship_hull_overlap.analyse([], HULLS, contact_rows=rows)["contacts"]
        self.assertEqual({name: value["pairSeconds"] for name, value in block["states"].items()},
                         {"bothFlying": 0.6, "oneFlying": 0.2, "bothStanding": 0.2})
        self.assertEqual({name: value["pairSeconds"] for name, value in block["relations"].items()},
                         {"matesOnLanes": 0.2, "matesOffLanes": 0.2, "other": 0.6})
        self.assertEqual({name: value["pairSeconds"] for name, value in block["headings"].items()},
                         {"sameWay": 0.2, "crossing": 0.2, "headOn": 0.2})

    def test_contact_ship_seconds_come_from_the_tick_file_else_the_order_log(self):
        ticks = [{"time": str(0.2 * i), "planning": "3", "notPlanning": "2"} for i in range(10)]
        block = ship_hull_overlap.analyse([], HULLS, contact_rows=[contact(0.0)], tick_rows=ticks)["contacts"]
        self.assertEqual(block["shipSeconds"], 10.0)
        self.assertEqual(block["shipSecondsSource"], "avoidance")
        self.assertEqual(block["pairSecondsPer1000ShipSeconds"], 20.0)
        fallback = ship_hull_overlap.analyse(ship(1, 0.0), HULLS, contact_rows=[contact(0.0)])["contacts"]
        self.assertEqual(fallback["shipSecondsSource"], "orderLog")
        self.assertEqual(fallback["shipSeconds"], 11)
        self.assertEqual(fallback["legacy"]["pairSeconds"], 0)

    def test_hold_row_before_an_episode_is_its_warning(self):
        warned = [dict(hold(7.0, 2, 0.0, 0.0, "exhausted 1f"), repeat="1"), dict(hold(7.2, 2, 0.0, 0.0, "x"), repeat="0")]
        rows = [contact(time) for time in (10.0, 10.2)] + [contact(30.0, shipA="3", shipB="4")]
        block = ship_hull_overlap.analyse([], HULLS, warned + [hold(30.2, 4, 0.0, 0.0, "exhausted 3m")],
                                          contact_rows=rows)["contacts"]
        self.assertEqual(block["warnings"]["warningSeconds"]["median"], 3.0)
        self.assertEqual((block["warnings"]["namedBefore"], block["warnings"]["namedOnlyAfter"],
                          block["warnings"]["neverNamed"]), (1, 1, 0))
        self.assertEqual(block["repeatShare"], 50.0)

    def test_contact_row_lasts_until_the_next_planning_tick(self):
        # Ticks 0.25 s apart (4x game speed), then a 1.0 s pause: a row counts the real gap, a pause at most 0.5 s.
        ticks = [{"time": time, "planning": "2", "notPlanning": "0", "flatContacts": "3"}
                 for time in ("0.00", "0.25", "0.50", "1.50")]
        rows = [contact("0.00"), contact("0.50")]
        block = ship_hull_overlap.analyse([], HULLS, contact_rows=rows, tick_rows=ticks)["contacts"]
        self.assertEqual(block["pairSeconds"], 0.8)
        self.assertEqual(block["shipSeconds"], 2.5)
        self.assertEqual(block["flatPairSeconds"], 3.8)

    def test_naming_on_the_first_contact_tick_is_no_warning(self):
        rows = [contact(10.0), contact(10.2)]
        block = ship_hull_overlap.analyse([], HULLS, [hold(10.0, 2, 0.0, 0.0, "exhausted 1m")],
                                          contact_rows=rows)["contacts"]
        self.assertEqual((block["warnings"]["namedBefore"], block["warnings"]["namedOnlyAfter"]), (0, 1))

    def test_contact_heights_split_one_height_from_two(self):
        rows = [contact(0.0, yA="-154.0", yB="-154.0"), contact(0.2, yA="-154.0", yB="-68.0")]
        block = ship_hull_overlap.analyse([], HULLS, contact_rows=rows)["contacts"]
        self.assertEqual({name: value["pairSeconds"] for name, value in block["heights"].items()},
                         {"sameHeight": 0.2, "otherHeight": 0.2})
        self.assertIsNone(ship_hull_overlap.analyse([], HULLS, contact_rows=[contact(0.0)])["contacts"]["heights"])

    def test_missing_height_log_is_unavailable_and_changes_nothing_else(self):
        log = ship(1, 0.0) + ship(2, 0.0, z=90.0, destination=(0.0, 2000.0))
        without = ship_hull_overlap.analyse(log, HULLS, contact_rows=[contact(0.0)])
        self.assertEqual(without["height"], {"available": False})
        with_log = ship_hull_overlap.analyse(log, HULLS, contact_rows=[contact(0.0)],
                                             height_rows=[height(1.0, 1, "shifted", "up", 20.0, 2.0)])
        self.assertTrue(with_log["height"]["available"])
        without.pop("height")
        with_log.pop("height")
        self.assertEqual(with_log, without)

    def test_height_log_counts_every_outcome(self):
        rows = [height(1.0, 1, "shifted", "up", 20.0, 2.0), height(2.0, 2, "late", "down", -30.0),
                height(3.0, 3, "noSide"), height(4.0, 4, "shifted", "up", 10.0, 4.0),
                height(5.0, 2, "extended", "down", -40.0, seconds=3.0),
                height(7.0, 2, "held", "down", -40.0, seconds=5.0),
                height(11.0, 1, "released", seconds=10.0), height(42.0, 2, "released", seconds=40.0)]
        ticks = [{"time": str(0.2 * i), "planning": "3", "notPlanning": "2"} for i in range(10)]
        block = ship_hull_overlap.analyse([], HULLS, contact_rows=[contact(0.0)], tick_rows=ticks,
                                          height_rows=rows)["height"]
        self.assertEqual({key: block[key] for key in ("assignments", "late", "extended", "noSide", "held", "released")},
                         {"assignments": 3, "late": 1, "extended": 1, "noSide": 1, "held": 1, "released": 2})
        self.assertEqual((block["lateShare"], block["unresolvedShare"]), (33.3, 25.0))
        self.assertEqual(block["side"], {"up": 2, "down": 1})
        self.assertEqual(block["shift"], {"median": 20.0, "p90": 30.0, "max": 30.0})
        self.assertEqual(block["lead"], {"median": 3.0, "p90": 4.0})
        self.assertEqual(block["offBase"], {"totalSeconds": 50.0, "median": 25.0, "p90": 40.0, "max": 40.0,
                                            "over30": 1, "openAtEnd": 1})
        self.assertEqual(block["perShipMinute"], 18.0, "3 assignments in the contact block's 10 ship-seconds")

    def test_ship_shifted_again_after_its_release_is_open_at_end(self):
        rows = [height(1.0, 1, "shifted", "up", 20.0, 2.0), height(5.0, 1, "released", seconds=4.0),
                height(6.0, 1, "late", "down", -20.0), height(7.0, 2, "shifted", "up", 20.0, 1.0),
                height(9.0, 2, "held", seconds=2.0), height(12.0, 2, "released", seconds=5.0)]
        block = ship_hull_overlap.analyse([], HULLS, height_rows=rows)["height"]
        self.assertEqual(block["offBase"]["openAtEnd"], 1)

    def test_release_counts_over_30_seconds_only_above_30(self):
        rows = [height(1.0, ship_id, "released", seconds=seconds)
                for ship_id, seconds in ((1, 30.0), (2, 30.5), (3, 90.0))]
        block = ship_hull_overlap.analyse([], HULLS, height_rows=rows)["height"]
        self.assertEqual(block["offBase"]["over30"], 2)
        self.assertEqual(block["offBase"]["openAtEnd"], 0)

    def test_unresolved_share_is_zero_without_assignments_or_no_side(self):
        block = ship_hull_overlap.analyse([], HULLS, height_rows=[height(1.0, 1, "held", seconds=2.0)])["height"]
        self.assertEqual((block["assignments"], block["noSide"], block["unresolvedShare"]), (0, 0, 0.0))
        self.assertIsNone(block["perShipMinute"], "no ship-seconds in an empty order log")

    def test_ship_registered_before_the_first_tick_gives_no_clock_reading(self):
        ships_file = [{"time": "0.00", "orderTime": "69.0", "shipId": "7", "entityId": "2"},
                      {"time": "40.0", "orderTime": "60.0", "shipId": "9", "entityId": "1"}]
        result = ship_hull_overlap.analyse(ship(1, 0.0) + ship(2, 500.0), HULLS, [], ships_file)
        self.assertEqual(result["planner"]["clockOffset"], 20.0)

    def test_shipped_ship_data_has_hull_boxes(self):
        hulls = ship_hull_overlap.load_hulls()
        self.assertTrue(hulls)
        for half_length, half_width, bottom, top in hulls.values():
            self.assertGreater(half_length, 0.0)
            self.assertGreater(half_width, 0.0)
            self.assertLess(bottom, top)


if __name__ == "__main__":
    unittest.main()
