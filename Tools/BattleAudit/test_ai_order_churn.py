"""Regression coverage for the enemy AI order churn metrics."""
import pathlib
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import ai_order_churn  # noqa: E402


def order_row(time, kind, entity=1, issuer="executor", order="AttackMove", target="0", x=0.0, z=0.0, reason=""):
    return {"timeScaledSinceStartup": str(time), "kind": kind, "player": "Player1", "entityId": str(entity),
            "order": order, "targetId": target, "destinationX": str(x), "destinationZ": str(z),
            "issuer": issuer, "reason": reason}


def switch_row(kind, reason):
    return {"kind": kind, "reason": reason}


class OrderMetricsTests(unittest.TestCase):
    def test_ship_internal_attack_move_rows_are_not_orders(self):
        metrics = ai_order_churn.order_metrics([
            order_row(0, "issued"),
            order_row(1, "attackMove", issuer=""),
            order_row(2, "attackMove", issuer=""),
            order_row(60, "issued", x=2000)])
        self.assertAlmostEqual(metrics["orders_per_ship_minute"], 2.0)
        self.assertAlmostEqual(metrics["median_gap"], 60.0)

    def test_orders_from_other_issuers_do_not_count(self):
        metrics = ai_order_churn.order_metrics([
            order_row(0, "issued"),
            order_row(10, "issued", issuer="", x=2000),
            order_row(20, "issued", issuer="dedup", x=4000),
            order_row(60, "issued", x=6000)])
        self.assertAlmostEqual(metrics["orders_per_ship_minute"], 2.0)

    def test_a_battle_without_ai_orders_has_no_metrics(self):
        self.assertIsNone(ai_order_churn.order_metrics([order_row(0, "issued", issuer="")]))

    def test_double_logged_order_counts_once(self):
        metrics = ai_order_churn.order_metrics([
            order_row(0, "issued"), order_row(0.01, "issued"), order_row(60, "issued", x=2000)])
        self.assertAlmostEqual(metrics["orders_per_ship_minute"], 2.0)

    def test_goal_changes_and_returns_are_shares_of_follow_up_orders(self):
        metrics = ai_order_churn.order_metrics([
            order_row(0, "issued", x=0),
            order_row(1, "issued", x=2000),
            order_row(10, "issued", x=0),
            order_row(20, "issued", x=10),
            order_row(60, "issued", x=10)])
        self.assertAlmostEqual(metrics["under_2"], 0.25)
        self.assertAlmostEqual(metrics["flips"], 0.25)
        self.assertAlmostEqual(metrics["same_goal"], 0.5)

    def test_refused_orders_count_per_ship_minute_by_reason(self):
        metrics = ai_order_churn.order_metrics([
            order_row(0, "issued"),
            order_row(5, "kept", reason="kept=dwell refused=Attack"),
            order_row(6, "kept", reason="kept=dwell refused=Attack"),
            order_row(7, "kept", reason="kept=engaged refused=Guard"),
            order_row(60, "issued", x=2000)])
        self.assertAlmostEqual(metrics["kept_dwell"], 2.0)
        self.assertAlmostEqual(metrics["kept_engaged"], 1.0)


class SwitchMetricsTests(unittest.TestCase):
    def test_first_state_of_a_group_is_not_a_switch(self):
        metrics = ai_order_churn.switch_metrics([
            switch_row("stateSwitch", "group=1; from=none; to=RebuildFleet; heldSeconds=0.0"),
            switch_row("stateSwitch", "group=1; from=RebuildFleet; to=CaptureZone; heldSeconds=12.0")])
        self.assertEqual(metrics["states"], 1)

    def test_early_switch_is_a_better_target_taken_before_the_minimum_hold(self):
        metrics = ai_order_churn.switch_metrics([
            switch_row("objectiveSwitch", "domain=patrol;fromId=a;toId=b;heldSeconds=3.0;cause=better"),
            switch_row("objectiveSwitch", "domain=patrol;fromId=b;toId=c;heldSeconds=12.0;cause=better"),
            switch_row("objectiveSwitch", "domain=capture; fromId=c; toId=d; heldSeconds=2.0; cause=invalid:stalled")])
        self.assertEqual(metrics["objectives"], 3)
        self.assertEqual(metrics["early"], 1)
        self.assertEqual(metrics["domains"], {"patrol": 2, "capture": 1})


if __name__ == "__main__":
    unittest.main()
