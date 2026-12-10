"""Regression coverage for the per-AI battle gates."""
import csv
import pathlib
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import ai_order_churn  # noqa: E402
import battle_gates  # noqa: E402

AI_HEADER = ["time", "kind", "player", "faction", "state", "committed", "ownShips", "body", "rallying", "enemyShips",
             "fleetAdvantage", "localAdvantage", "localThreat", "baseThreat", "category", "counter", "unit", "price",
             "money", "reason"]
ORDER_HEADER = ["timeScaledSinceStartup", "kind", "player", "entityId", "order", "targetId", "destinationX",
                "destinationZ", "hull", "shields", "reason", "issuer"]


def ai(time, kind, reason="", player="Player1"):
    return {"time": str(time), "kind": kind, "player": player, "reason": reason}


def order(time, kind, entity=1, x=0.0, hull="100", reason="", player="Player1"):
    return {"timeScaledSinceStartup": str(time), "kind": kind, "player": player, "entityId": str(entity),
            "order": "AttackMove", "targetId": "0", "destinationX": str(x), "destinationZ": "0", "hull": hull,
            "shields": "0", "reason": reason, "issuer": "executor" if kind == "issued" else ""}


def decisions(minutes=10.0, player="Player1"):
    """Decision rows spanning the given AI minutes."""
    return [ai(0, "decision", "group=1; groupKind=main; x", player), ai(minutes * 60, "sample", "", player)]


def write_csv(path, header, rows):
    with open(path, "w", newline="", encoding="utf-8") as stream:
        writer = csv.DictWriter(stream, fieldnames=header, restval="")
        writer.writeheader()
        writer.writerows(rows)


def round_trip(header, rows):
    """Rows written to a temporary CSV and read back as the command reads them."""
    with tempfile.TemporaryDirectory() as directory:
        path = pathlib.Path(directory) / "Loading_20260101_000000_ai.csv"
        write_csv(path, header, rows)
        return list(ai_order_churn.read(path))


def home_rows(mine_seconds):
    return [ai(25, "zoneOwner", "id=site:23;point=2;kind=Satellite;from=None;owner=Player1;battleTime=8.3"),
            ai(26, "zoneOwner", "id=site:28;point=3;kind=Satellite;from=None;owner=Player3;battleTime=8.5",
               "Player3"),
            ai(30, "zoneOwner", "id=site:27;point=3;kind=Mining;from=None;owner=Player1;battleTime=12.0"),
            ai(40, "zoneOwner", f"id=site:22;point=2;kind=Mining;from=None;owner=Player1;battleTime={mine_seconds}")]


class HomeMineTests(unittest.TestCase):
    def test_home_mine_owned_in_time_passes(self):
        self.assertEqual(battle_gates.home_mine(home_rows(29.7), "Player1"), "29.7 PASS")

    def test_home_mine_owned_late_fails_and_other_mines_do_not_count(self):
        self.assertEqual(battle_gates.home_mine(home_rows(168.5), "Player1"), "168.5 FAIL")

    def test_home_mine_taken_before_any_satellite_marks_the_home_point(self):
        rows = [ai(50, "zoneOwner", "id=site:12;point=0;kind=Mining;from=None;owner=Player1;battleTime=42.9"),
                ai(70, "zoneOwner", "id=site:36;point=9;kind=Satellite;from=None;owner=Player1;battleTime=61.9")]
        self.assertEqual(battle_gates.home_mine(rows, "Player1"), "42.9 PASS")


class ChurnTests(unittest.TestCase):
    @staticmethod
    def orders(gap, kept):
        rows = [order(index * gap, "issued", x=index * 1000) for index in range(int(60 / gap) + 1)]
        rows += [order(1 + index * 0.1, "kept", reason="kept=dwell") for index in range(kept)]
        return sorted(rows, key=lambda row: float(row["timeScaledSinceStartup"]))  # files are time-ordered

    def test_calm_orders_pass(self):
        cells = battle_gates.churn([], self.orders(10, 3), "Player1", 1.0)
        self.assertEqual(cells[1], "3.00 PASS")
        self.assertEqual(cells[2], "0% PASS")

    def test_churning_orders_fail(self):
        cells = battle_gates.churn([], self.orders(1, 4), "Player1", 1.0)
        self.assertEqual(cells[1], "4.00 FAIL")
        self.assertEqual(cells[2], "100% FAIL")

    def test_other_players_orders_do_not_count(self):
        rows = self.orders(10, 0) + [order(0.5 * index, "issued", entity=9, x=index * 1000, player="Player2")
                                     for index in range(100)]
        self.assertEqual(battle_gates.churn([], rows, "Player1", 1.0)[2], "0% PASS")

    def test_early_switches_fail_per_domain(self):
        rows = [ai(1, "objectiveSwitch", "group=1;domain=strike;heldSeconds=3.0;cause=better"),
                ai(2, "objectiveSwitch", "group=1;domain=gather; heldSeconds=12.0; cause=better"),
                ai(3, "objectiveSwitch", "group=1;domain=gather; heldSeconds=2.0; cause=invalid:stalled")]
        self.assertEqual(battle_gates.churn(rows, None, "Player1", 1.0)[3], "1 FAIL (strike:1)")

    def test_late_or_forced_switches_pass(self):
        rows = [ai(2, "objectiveSwitch", "group=1;domain=gather; heldSeconds=12.0; cause=better")]
        self.assertEqual(battle_gates.churn(rows, None, "Player1", 1.0)[3], "0 PASS")

    def test_state_switch_rate(self):
        rows = [ai(0, "stateSwitch", "group=1; from=none; to=RebuildFleet")] + \
               [ai(index, "stateSwitch", "group=1; from=Hold; to=CaptureZone") for index in range(1, 6)]
        self.assertEqual(battle_gates.churn(rows, None, "Player1", 1.25)[4], "4.00 PASS")
        self.assertEqual(battle_gates.churn(rows, None, "Player1", 1.0)[4], "5.00 FAIL")


class ReinforcementTests(unittest.TestCase):
    def test_every_long_episode_reinforced_passes(self):
        rows = [ai(100, "zoneDefense", "zone=zone:1; event=start; present=0; assigned=2; attackers=3; seconds=0"),
                ai(112, "zoneDefense", "zone=zone:1;event=arrive;present=2"),
                ai(150, "zoneDefense", "zone=zone:1; event=end; seconds=50"),
                ai(200, "zoneDefense", "zone=zone:2; event=start"),
                ai(210, "zoneDefense", "zone=zone:2; event=end")]
        self.assertEqual(battle_gates.reinforcement(rows, "Player1"), "1/1, median 12.0 s PASS")

    def test_unreinforced_long_episode_fails(self):
        rows = [ai(100, "zoneDefense", "zone=zone:1; event=start"),
                ai(150, "zoneDefense", "zone=zone:1; event=end"),
                ai(151, "zoneDefense", "zone=zone:1; event=arrive")]
        self.assertEqual(battle_gates.reinforcement(rows, "Player1"), "0/1 FAIL")

    def test_zone_already_holding_own_ships_is_defended(self):
        rows = [ai(100, "zoneDefense", "zone=zone:1; event=start; present=22; assigned=23; attackers=1"),
                ai(150, "zoneDefense", "zone=zone:1; event=end")]
        self.assertEqual(battle_gates.reinforcement(rows, "Player1"), "1/1, median 0.0 s PASS")

    def test_siege_or_station_defense_excuses_an_unreinforced_zone(self):
        rows = [ai(100, "zoneDefense", "zone=zone:1; event=start; present=0; assigned=3"),
                ai(110, "zoneAlloc", "pool=4;reserve=21;recall=siege"),
                ai(150, "zoneDefense", "zone=zone:1; event=end"),
                ai(200, "zoneDefense", "zone=zone:2; event=start; present=0; assigned=0"),
                dict(ai(210, "sample"), state="DefendBase"),
                ai(250, "zoneDefense", "zone=zone:2; event=end")]
        self.assertEqual(battle_gates.reinforcement(rows, "Player1"), "0/0 (2 excused) PASS")

    def test_end_game_strike_recall_excuses_and_short_episodes_under_the_eta_are_ignored(self):
        rows = [ai(50, "zoneEval", "group=1;zone=zone:3;verdict=Go;eta=70.0"),
                ai(100, "zoneDefense", "zone=zone:3; event=start; present=0; assigned=2"),
                ai(150, "zoneDefense", "zone=zone:3; event=end"),
                ai(200, "zoneDefense", "zone=zone:4; event=start; present=0; assigned=2"),
                ai(210, "zoneAlloc", "pool=4;recall=endGameStrike"),
                ai(260, "zoneDefense", "zone=zone:4; event=end")]
        self.assertEqual(battle_gates.reinforcement(rows, "Player1"), "0/0 (1 excused) PASS")

    def test_armada_answer_switches(self):
        rows = [ai(1, "armadaPick", "group=1; armada=4; answer=intercept; cause=better"),
                ai(2, "armadaPick", "group=1; armada=4; answer=intercept; cause=kept"),
                ai(3, "armadaPick", "group=1; armada=none; answer=none; cause=invalid:gone")]
        self.assertEqual(battle_gates.armada_switches(rows, "Player1", 2.0), "1.00 PASS")
        self.assertEqual(battle_gates.armada_switches(rows, "Player1", 1.0), "2.00 FAIL")


class EngageThenLoseTests(unittest.TestCase):
    @staticmethod
    def fight(retreat, state="EngageLocal", drop_raw=0.5, end=200):
        rows = [ai(100, "localRating", "group=1; event=start; raw=1.4; startRaw=1.4; own=4/4000; hostile=3/2000"),
                ai(101, "stateSwitch", f"group=1; from=Hold; to={state}"),
                ai(110, "localRating", f"group=1; event=change; raw={drop_raw}; startRaw=1.4"),
                ai(115, "shipLost", "group=1; ship=8; type=CR70; state=EngageLocal; answer=none; inFight=True"),
                ai(116, "localRating", "group=2; event=change; raw=0.1"),
                ai(end, "localRating", "group=1; event=end; raw=0.3"),
                ai(end + 10, "stateSwitch", "group=1; from=EngageLocal; to=RetreatValue")]
        if retreat:
            rows.append(ai(120, "stateSwitch", "group=1; from=EngageLocal; to=RetreatValue; bypass=losingFight"))
        return rows

    def test_losing_fight_with_pull_back_passes(self):
        self.assertEqual(battle_gates.engage_then_lose(self.fight(True), "Player1"), "1/1 pulled back PASS")

    def test_losing_fight_without_pull_back_fails(self):
        self.assertEqual(battle_gates.engage_then_lose(self.fight(False), "Player1"), "0/1 pulled back FAIL")

    def test_station_defense_and_a_fight_above_the_line_are_no_events(self):
        self.assertEqual(battle_gates.engage_then_lose(self.fight(False, state="DefendBase"), "Player1"),
                         "0/0 pulled back PASS")
        self.assertEqual(battle_gates.engage_then_lose(self.fight(False, drop_raw=0.8), "Player1"),
                         "0/0 pulled back PASS")

    def test_a_group_already_retreating_at_the_drop_passes(self):
        rows = self.fight(False)
        rows.append(ai(105, "stateSwitch", "group=1; from=EngageLocal; to=RetreatValue; bypass=disengage"))
        self.assertEqual(battle_gates.engage_then_lose(rows, "Player1"), "1/1 pulled back PASS")

    def test_a_fight_that_ends_soon_after_the_drop_passes(self):
        self.assertEqual(battle_gates.engage_then_lose(self.fight(False, end=125), "Player1"),
                         "1/1 pulled back PASS")

    def test_fight_started_below_even_is_not_an_event(self):
        rows = [row for row in self.fight(False) if "event=start" not in row["reason"]]
        rows.append(ai(100, "localRating", "group=1; event=start; raw=0.8; own=4/4000"))
        self.assertEqual(battle_gates.engage_then_lose(rows, "Player1"), "0/0 pulled back PASS")

    # 162443: zone groups "started" a fight at 44.9 and 100 against 1-2 hostile units worth 0.
    def test_fight_started_with_no_real_hostile_is_not_an_event(self):
        rows = [row for row in self.fight(False) if "event=start" not in row["reason"]]
        rows.append(ai(100, "localRating", "group=1; event=start; raw=44.894; own=2/1250; hostile=1/0"))
        self.assertEqual(battle_gates.engage_then_lose(rows, "Player1"), "0/0 pulled back PASS")
        rows[-1] = ai(100, "localRating", "group=1; event=start; raw=14.5; own=2/1250; hostile=1/0")
        self.assertEqual(battle_gates.engage_then_lose(rows, "Player1"), "0/1 pulled back FAIL")

    # d13573241: the AI retakes a start rating older than 60 s; the losing line follows the restart row.
    @staticmethod
    def restarted_fight(drop_raw):
        return [ai(100, "localRating", "group=1; event=start; raw=4.5; startRaw=4.5; own=4/4000; hostile=3/2000"),
                ai(101, "stateSwitch", "group=1; from=Hold; to=EngageLocal"),
                ai(160, "localRating", "group=1; event=restart; raw=1.2; startRaw=1.2; fightSeconds=60"),
                ai(170, "localRating", f"group=1; event=change; raw={drop_raw}; startRaw=1.2"),
                ai(300, "localRating", "group=1; event=end; raw=0.3")]

    def test_a_drop_under_the_original_line_but_not_the_restarted_one_is_no_event(self):
        self.assertEqual(battle_gates.engage_then_lose(self.restarted_fight(0.9), "Player1"),
                         "0/0 pulled back PASS")

    def test_a_drop_under_the_restarted_line_without_pull_back_fails(self):
        self.assertEqual(battle_gates.engage_then_lose(self.restarted_fight(0.5), "Player1"),
                         "0/1 pulled back FAIL")


class LossesTests(unittest.TestCase):
    def test_losses_by_state_and_answer_with_unattributed_rest(self):
        ai_rows = [ai(1, "shipLost", "group=1; state=EngageLocal; answer=none"),
                   ai(2, "shipLost", "group=1; state=Hold; answer=intercept"),
                   ai(3, "shipLost", "group=1; state=Hold; answer=intercept")]
        order_rows = [order(1, "release", entity=index, hull="0.0") for index in range(5)] + \
                     [order(1, "release", entity=9, hull="55.0")]
        lines = battle_gates.losses_table(ai_rows, order_rows, "Player1", 2.0)
        self.assertIn("| Hold/intercept | 2 | 1.00 |", lines)
        self.assertIn("| EngageLocal | 1 | 0.50 |", lines)
        self.assertIn("| unattributed | 2 | 1.00 |", lines)
        self.assertIn("| total | 5 | 2.50 |", lines)


class MissingRowsTests(unittest.TestCase):
    def test_older_logs_print_no_rows_never_pass(self):
        ai_rows = round_trip(AI_HEADER, decisions(10.0) + decisions(10.0, "Player2"))
        report = battle_gates.report(ai_rows, round_trip(ORDER_HEADER, [order(0, "release", hull="0")]))
        player_rows = [line for line in report.splitlines() if line.startswith("| Player")]
        self.assertEqual(len(player_rows), 2)
        for line in player_rows:
            cells = [cell.strip() for cell in line.strip("|").split("|")]
            self.assertTrue(all(cell == battle_gates.NO_ROWS for cell in cells[1:]), line)
        self.assertNotIn("PASS", report)

    def test_battle_paths_accept_stamp_or_ai_csv(self):
        ai_path, orders_path = battle_gates.battle_paths("20261205_145834", "BattleTelemetry")
        self.assertEqual(ai_path.name, "Loading_20261205_145834_ai.csv")
        self.assertEqual(orders_path.name, "Loading_20261205_145834_ai_orders.csv")
        ai_path, orders_path = battle_gates.battle_paths("x/Loading_1_ai.csv", "ignored")
        self.assertEqual(orders_path, pathlib.Path("x/Loading_1_ai_orders.csv"))


if __name__ == "__main__":
    unittest.main()
