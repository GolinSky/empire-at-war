"""Regression coverage for the enemy AI fleet report (hand-made rows in fixtures/fleet_report)."""
import pathlib
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import fleet_report  # noqa: E402

FIXTURES = pathlib.Path(__file__).with_name("fixtures") / "fleet_report"
AI_PATH = FIXTURES / "Loading_20260101_000000_ai.csv"


def jobs():
    enum = FIXTURES / "UnitTypes.txt"
    return fleet_report.read_fleet_jobs(FIXTURES / "FleetJobs", enum, enum)


def report():
    return fleet_report.report(fleet_report.read_csv(AI_PATH), None, jobs(),
                               fleet_report.read_map(fleet_report.find_map(AI_PATH)))


class FleetJobTests(unittest.TestCase):
    def test_first_own_job_wins_over_an_earlier_last_resort_entry(self):
        self.assertEqual(jobs()["Empire"]["Cruiser"], "Line:C")

    def test_ship_and_wing_jobs_read_their_unit_columns(self):
        self.assertEqual(jobs()["Empire"]["Capital"], "Anchor:Q")
        self.assertEqual(jobs()["Empire"]["Bomber"], "BomberStrike:Q")

    def test_support_job_is_named(self):
        self.assertEqual(jobs()["Empire"]["Jammer"], "Support:Q")

    def test_a_later_support_entry_keeps_the_first_own_job(self):
        self.assertEqual(jobs()["Empire"]["Cruiser"], "Line:C")

    def test_a_unit_with_several_jobs_is_labelled_by_its_best_own_grade(self):
        self.assertEqual(jobs()["Empire"]["Carrier"], "Artillery:S")


class ReportTests(unittest.TestCase):
    def test_purchases_show_job_grade_and_the_logged_path(self):
        text = report()
        self.assertIn("1 x Cruiser                    Line:C             plan", text)
        self.assertIn("1 x Cruiser                    Line:C             fallback", text)

    def test_rows_without_a_path_field_get_an_approximate_path(self):
        self.assertIn("1 x Capital                    Anchor:Q           fallback approx", report())

    def test_landing_wait_and_units_never_landed(self):
        text = report()
        self.assertIn("landings: 1; purchase -> landing median 0.7 min", text)
        self.assertIn("sincePurchase field: median 0.7 min", text)
        self.assertIn("bought but never landed: 2", text)

    def test_spawn_heading_from_facing_and_face_at(self):
        self.assertIn("flank                      n=1 median 0 deg", report())

    def test_capacity_wait_plan_and_new_rows(self):
        text = report()
        self.assertIn("purchase avg 60 max 60 / 240, live avg 30 max 30 / 120", text)
        self.assertIn("wave 1..1", text)
        self.assertIn("have/want at window end: Anchor:0/1,Line:0/2,Support:0/1", text)
        self.assertIn("(fallbackJobFull, 1 rows): Cruiser/Line 1", text)
        self.assertIn("group 1 main Hold ships 1: Line:C=1", text)

    def test_platform_rows_and_map(self):
        text = report()
        self.assertIn("placementDeferred 1 rows", text)
        self.assertIn("excluded split: destroyed=0 hazard=96 exclusionArea=0", text)
        self.assertIn("heldZone (0.0 0.0) cause=hazard", text)
        self.assertIn("capturable zones inside a hazard's bounds: 5", text)

    def test_missing_row_kinds_print_no_rows(self):
        text = report()
        self.assertIn(f"landingHeldForStronger: {fleet_report.NO_ROWS}", text)
        self.assertIn(f"  fleet plan: {fleet_report.NO_ROWS}", text)  # the second window has no fleetPlan row

    def test_a_log_without_purchases_reports_no_rows(self):
        self.assertIn(fleet_report.NO_ROWS, fleet_report.report([], None, {}, None))


if __name__ == "__main__":
    unittest.main()
