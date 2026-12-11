"""Regression coverage for the own-layer ship overlap audit."""
import pathlib
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import ship_overlap  # noqa: E402

# shipType -> (tier, tier height, hull bottom, hull top, navigation radius)
SHIPS = {"Small": (6, 65.0, -5.0, 5.0, 10.0), "Large": (6, 65.0, -20.0, 20.0, 30.0),
         "Low": (2, -154.0, -5.0, 5.0, 10.0)}


def row(time, entity, ship, x, z=0.0, moving=True, destination=(0.0, 0.0), y=None):
    return {"timeScaledSinceStartup": str(time), "entityId": str(entity), "shipType": ship, "x": str(x),
            "z": str(z), "moving": "1" if moving else "0", "destinationX": str(destination[0]),
            "destinationZ": str(destination[1]), "y": "" if y is None else str(y)}


def pair(first, second):
    """Two ships for two log rows 1 s apart (one interpolated second each)."""
    return [row(0, 1, *first[:2], **first[2]), row(1, 1, *first[:2], **first[2]),
            row(0, 2, *second[:2], **second[2]), row(1, 2, *second[:2], **second[2])]


class ShipOverlapTests(unittest.TestCase):
    def summary(self, rows):
        return ship_overlap.summary(*ship_overlap.analyse(rows, SHIPS))

    def test_close_pair_on_one_layer_overlaps_deep(self):
        result = self.summary(pair(("Small", 0.0, {"destination": (0, 0)}),
                                   ("Small", 5.0, {"destination": (100, 0)})))
        self.assertEqual(result["flyingOverlapped"], 100.0)
        self.assertEqual(result["flyingDeep"], 100.0)
        self.assertEqual(result["flyingVsFlying"], 100.0)

    def test_pair_outside_contact_distance_does_not_overlap(self):
        result = self.summary(pair(("Small", 0.0, {}), ("Small", 18.5, {})))
        self.assertEqual(result["flyingOverlapped"], 0.0)

    def test_other_tier_spans_do_not_overlap(self):
        result = self.summary(pair(("Small", 0.0, {}), ("Low", 5.0, {})))
        self.assertEqual(result["flyingOverlapped"], 0.0)

    def test_live_height_replaces_tier_height(self):
        result = self.summary(pair(("Small", 0.0, {"y": 65.0}), ("Low", 5.0, {"y": 60.0})))
        self.assertEqual(result["flyingOverlapped"], 100.0)

    def test_stacked_destinations_leave_the_like_for_like_baseline(self):
        result = self.summary(pair(("Small", 0.0, {"destination": (50, 0)}),
                                   ("Small", 5.0, {"destination": (52, 0)})))
        self.assertEqual(result["flyingOverlapped"], 100.0)
        self.assertEqual(result["flyingOverlappedDestinationsApart"], 0.0)
        self.assertEqual(result["flyingPairDestinationGaps"]["< 0.9"], 100.0)

    def test_standing_partner_destination_is_its_position(self):
        # The standing ship's logged destination is stale; its position (30, 0) counts, 70 = 1.75 contacts away.
        result = self.summary(pair(("Small", 0.0, {"destination": (100, 0)}),
                                   ("Large", 30.0, {"moving": False, "destination": (100, 0)})))
        self.assertEqual(result["flyingOverlapped"], 100.0)
        self.assertEqual(result["flyingVsStanding"], 100.0)
        self.assertEqual(result["flyingOverlappedDestinationsApart"], 100.0)
        self.assertEqual(result["standingOverlapped"], 100.0)

    def test_rows_further_apart_than_the_gap_are_not_interpolated(self):
        rows = [row(0, 1, "Small", 0.0), row(10, 1, "Small", 0.0),
                row(0, 2, "Small", 5.0), row(10, 2, "Small", 5.0)]
        self.assertEqual(self.summary(rows)["shipSeconds"], 0)

    def test_shipped_ship_data_loads_tier_heights_and_spans(self):
        ships = ship_overlap.load_ships()
        self.assertTrue(ships)
        for tier, height, bottom, top, radius in ships.values():
            self.assertIn(tier, range(len(ship_overlap.TIER_NAMES)))
            self.assertLess(bottom, top)
            self.assertGreater(radius, 0.0)


if __name__ == "__main__":
    unittest.main()
