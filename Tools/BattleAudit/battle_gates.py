"""Enemy AI gates for one battle, as one markdown pass/fail table row per AI player.

Reads BattleTelemetry Loading_<stamp>_ai.csv and Loading_<stamp>_ai_orders.csv. A gate whose telemetry
rows are absent (older logs) prints `n/a (no rows)`, never PASS.

    python Tools/BattleAudit/battle_gates.py <stamp | path to *_ai.csv> [--dir <BattleTelemetry dir>]
"""
import argparse
import collections
import os
import pathlib
import statistics
import sys

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import ai_order_churn  # noqa: E402

DEFAULT_DIR = pathlib.Path(os.environ.get("USERPROFILE", "~")).expanduser() / \
    "AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry"
NO_ROWS = "n/a (no rows)"
AI_ROW_KINDS = ("decision", "sample")

HOME_MINE_MAX_SECONDS = 75.0
KEPT_DWELL_MAX = 3.5           # per ship-minute
SHORT_GAP_MAX_SHARE = 0.10     # share of order gaps < 2 s
STATE_SWITCH_MAX = 4.3         # per AI-minute
ARMADA_SWITCH_MAX = 1.0        # per AI-minute
DEFENSE_MIN_SECONDS = 30.0     # shorter zone-under-attack episodes need no reinforcement
LOSING_FIGHT_DROP = 2.0        # EnemyStrategicDecisionModel.LOSING_FIGHT_DROP: start raw / this = losing line
PULL_BACK_SECONDS = 30.0       # a pull-back (or the fight's end) within this long after the drop counts
# A fight that starts rated this high had no real hostile in it: the rows carry no "hostile present" fact, so the
# start rating is the signal (162443: zone groups started at 44.9 and 100 against 1-2 hostile units worth 0; real
# fights started at 1-14.5).
NO_HOSTILE_START_RAW = 20.0
RETREAT_STATE = "RetreatValue"
DEFEND_STATE = "DefendBase"

COLUMNS = ["AI", "home mine s", "orders/ship-min", "kept dwell/ship-min", "gaps <2 s", "early switches",
           "state switches/AI-min", "reinforced zones", "armada switches/AI-min", "engage-then-lose"]


def fields(row):
    """key=value pairs of an event row's reason column; separators `;` or `; `, any order."""
    return {key: value.strip() for key, value in ai_order_churn.FIELD.findall(row.get("reason") or "")}


def mark(passed):
    return "PASS" if passed else "FAIL"


def ai_players(ai_rows):
    return sorted({row["player"] for row in ai_rows if row["kind"] in AI_ROW_KINDS})


def ai_minutes(ai_rows, player):
    """Minutes between the AI's first and last decision or sample row."""
    times = [float(row["time"]) for row in ai_rows if row["player"] == player and row["kind"] in AI_ROW_KINDS]
    return (max(times) - min(times)) / 60.0 if times else 0.0


def per_minute(count, minutes):
    return count / minutes if minutes > 0 else float("nan")


def home_mine(ai_rows, player):
    """Battle seconds when the AI first owns the mine at its home point.

    The home point is where the AI takes its first site (satellite or mine) with no previous owner. A first mine
    counts too: an AI that takes its home mine before its home satellites has no earlier satellite there.
    """
    owners = [(row, fields(row)) for row in ai_rows if row["kind"] == "zoneOwner"]
    if not owners:
        return NO_ROWS
    home = None
    for _, values in owners:
        if values.get("kind") in ("Satellite", "Mining") and values.get("from") == "None" and                 values.get("owner") == player:
            home = values.get("point")
            break
    if home is None:
        return "n/a (no home point)"
    for _, values in owners:
        if values.get("kind") == "Mining" and values.get("point") == home and values.get("owner") == player:
            seconds = float(values["battleTime"])
            return f"{seconds:.1f} {mark(seconds <= HOME_MINE_MAX_SECONDS)}"
    return "never FAIL"


def churn(ai_rows, order_rows, player, minutes):
    """Cells: orders/ship-min, kept dwell, gaps < 2 s, early switches, state switches/AI-min."""
    orders = None if order_rows is None else \
        ai_order_churn.order_metrics([row for row in order_rows if row["player"] == player])
    if orders is None:
        cells = [NO_ROWS] * 3
    else:
        cells = [f"{orders['orders_per_ship_minute']:.2f}",
                 f"{orders['kept_dwell']:.2f} {mark(orders['kept_dwell'] <= KEPT_DWELL_MAX)}",
                 f"{orders['under_2']:.0%} {mark(orders['under_2'] < SHORT_GAP_MAX_SHARE)}"]
    own = [row for row in ai_rows if row["player"] == player]
    if not any(row["kind"] == "objectiveSwitch" for row in ai_rows):
        cells.append(NO_ROWS)
    else:
        by_domain = collections.defaultdict(list)
        for row in own:
            if row["kind"] == "objectiveSwitch":
                by_domain[fields(row).get("domain", "?")].append(row)
        failing = {domain: ai_order_churn.switch_metrics(rows)["early"] for domain, rows in by_domain.items()}
        failing = {domain: count for domain, count in failing.items() if count}
        detail = " ".join(f"{domain}:{count}" for domain, count in sorted(failing.items()))
        cells.append(f"{sum(failing.values())} {mark(not failing)}" + (f" ({detail})" if detail else ""))
    if not any(row["kind"] == "stateSwitch" for row in ai_rows):
        cells.append(NO_ROWS)
    else:
        rate = per_minute(ai_order_churn.switch_metrics(own)["states"], minutes)
        cells.append(f"{rate:.2f} {mark(rate <= STATE_SWITCH_MAX)}")
    return cells


def defense_episodes(rows, last_time, with_zone=False):
    """(start, end, first arrival or None) per held-zone-under-attack episode; open episodes end at last_time.

    A zone that already holds own ships at the start (present > 0) counts as defended at once: the arrive row follows
    only a later ship (2026-12-05: 22 of 23 assigned ships present, no arrival row, counted as a failure).
    """
    episodes, open_episodes = [], {}
    for row in sorted(rows, key=lambda item: float(item["time"])):
        time, values = float(row["time"]), fields(row)
        zone, event = values.get("zone"), values.get("event")
        if event == "start":
            if zone in open_episodes:
                start, arrival = open_episodes[zone]
                episodes.append((start, time, arrival, zone))
            open_episodes[zone] = [time, time if int(values.get("present", "0")) > 0 else None]
        elif event == "arrive" and zone in open_episodes and open_episodes[zone][1] is None:
            open_episodes[zone][1] = time
        elif event == "end" and zone in open_episodes:
            start, arrival = open_episodes.pop(zone)
            episodes.append((start, time, arrival, zone))
    episodes.extend((start, last_time, arrival, zone) for zone, (start, arrival) in open_episodes.items())
    return episodes if with_zone else [episode[:3] for episode in episodes]


def zone_eta(own_rows, zone, start):
    """Seconds help needs to reach the zone: the last zoneEval eta for it at or before the episode start; 0 if none."""
    eta = 0.0
    for row in own_rows:
        if row["kind"] == "zoneEval" and float(row["time"]) <= start and f"zone={zone};" in row["reason"]:
            value = fields(row).get("eta")
            if value is not None:
                eta = float(value)
    return eta


EXCUSED_RECALLS = ("recall=siege", "recall=endGameStrike", "recall=turtle", "recall=lastStand")


def is_excused(own_rows, start, end):
    """The AI left the zone by rule: a recall (siege, end-game strike, turtle, last stand) or its station defense."""
    for row in own_rows:
        if not start <= float(row["time"]) <= end:
            continue
        if row["kind"] == "zoneAlloc" and any(recall in row["reason"] for recall in EXCUSED_RECALLS):
            return True
        if row["kind"] == "sample" and row.get("state") == DEFEND_STATE:
            return True
    return False


def reinforcement(ai_rows, player):
    """Reinforced/episodes for zone-under-attack episodes of at least DEFENSE_MIN_SECONDS.

    Unreinforced episodes the AI left by rule (siege goes on, station defense) are excused, not counted.
    """
    if not any(row["kind"] == "zoneDefense" for row in ai_rows):
        return NO_ROWS
    own = [row for row in ai_rows if row["player"] == player]
    last_time = max((float(row["time"]) for row in own), default=0.0)
    episodes = [episode for episode in defense_episodes([row for row in own if row["kind"] == "zoneDefense"],
                                                        last_time, with_zone=True)
                if episode[1] - episode[0] >= max(DEFENSE_MIN_SECONDS, zone_eta(own, episode[3], episode[0]))]
    episodes = [episode[:3] for episode in episodes]
    excused = sum(arrival is None and is_excused(own, start, end) for start, end, arrival in episodes)
    delays = [arrival - start for start, _, arrival in episodes if arrival is not None]
    counted = len(episodes) - excused
    median = f", median {statistics.median(delays):.1f} s" if delays else ""
    note = f" ({excused} excused)" if excused else ""
    return f"{len(delays)}/{counted}{median}{note} {mark(len(delays) == counted)}"


def armada_switches(ai_rows, player, minutes):
    if not any(row["kind"] == "armadaPick" for row in ai_rows):
        return NO_ROWS
    switches = sum(row["player"] == player and row["kind"] == "armadaPick" and fields(row).get("cause") != "kept"
                   for row in ai_rows)
    rate = per_minute(switches, minutes)
    return f"{rate:.2f} {mark(rate <= ARMADA_SWITCH_MAX)}"


def fight_windows(rows, last_time):
    """(group, start, end, own count) per localRating fight with raw >= 1 at start."""
    windows, open_windows = [], {}
    for row in sorted(rows, key=lambda item: float(item["time"])):
        time, values = float(row["time"]), fields(row)
        group, event = values.get("group"), values.get("event")
        if event == "start" and group not in open_windows and float(values.get("raw", "0")) >= 1.0:
            open_windows[group] = (time, int(values.get("own", "0").split("/")[0]))
        elif event == "end" and group in open_windows:
            start, count = open_windows.pop(group)
            windows.append((group, start, time, count))
    windows.extend((group, start, last_time, count) for group, (start, count) in open_windows.items())
    return windows


def engage_then_lose(ai_rows, player):
    """
    Fights that started at raw >= 1 and whose rating then fell to the AI's losing-fight line (raw <= start / 2 and
    raw < 1; a localRating restart row replaces the start from that row on), outside a station defense (no retreat
    there by design). PASS when each one pulled back (RetreatValue) or ended within PULL_BACK_SECONDS of that drop. A long fight the group keeps winning or one
    reinforced back above the line is no event, nor is a fight that started with no real hostile
    (start raw >= NO_HOSTILE_START_RAW).
    """
    if not any(row["kind"] == "localRating" for row in ai_rows):
        return NO_ROWS
    own = [(row, float(row["time"]), fields(row)) for row in ai_rows if row["player"] == player]
    last_time = max((time for _, time, _ in own), default=0.0)
    events, pulled = 0, 0
    for group, start, end, _ in fight_windows([row for row, _, _ in own if row["kind"] == "localRating"],
                                              last_time):
        in_fight = [(row, time, values) for row, time, values in own
                    if values.get("group") == group and start <= time <= end]
        start_raw = next(float(values["raw"]) for row, _, values in in_fight
                         if row["kind"] == "localRating" and values.get("event") == "start")
        if start_raw >= NO_HOSTILE_START_RAW:
            continue
        state, drop = None, None
        for row, time, values in in_fight:
            if row["kind"] == "stateSwitch":
                state = values.get("to")
            elif row["kind"] == "localRating" and values.get("event") == "restart":
                start_raw = float(values["raw"])  # the AI retakes an aged start rating; the line follows it
            elif row["kind"] == "localRating" and values.get("event") == "change":
                raw = float(values.get("raw", "1"))
                if raw < 1.0 and raw * LOSING_FIGHT_DROP <= start_raw and state != DEFEND_STATE:
                    drop = time
                    break
        if drop is None:
            continue
        events += 1
        # A group already retreating when its rating drops is pulling back (review 2026-12-06: 4 of 22 failures).
        before = [values.get("to") for row, time, values in own
                  if row["kind"] == "stateSwitch" and values.get("group") == group and time <= drop]
        pulled += bool(before) and before[-1] == RETREAT_STATE or end - drop <= PULL_BACK_SECONDS or any(
            row["kind"] == "stateSwitch" and values.get("to") == RETREAT_STATE and
            drop <= time <= drop + PULL_BACK_SECONDS for row, time, values in in_fight)
    return f"{pulled}/{events} pulled back {mark(pulled == events)}"


def losses_table(ai_rows, order_rows, player, minutes):
    """Markdown lines: losses and losses per minute by shipLost state (and answer), plus unattributed."""
    lines = [f"Losses by cause, {player}:", "", "| cause | losses | per min |", "|---|---|---|"]
    causes = collections.Counter()
    for row in ai_rows:
        if row["kind"] == "shipLost" and row["player"] == player:
            values = fields(row)
            answer = values.get("answer", "none")
            causes[values.get("state", "?") + ("" if answer == "none" else f"/{answer}")] += 1
    attributed = any(row["kind"] == "shipLost" for row in ai_rows)
    for cause, count in causes.most_common():
        lines.append(f"| {cause} | {count} | {per_minute(count, minutes):.2f} |")
    if order_rows is None:
        lines.append(f"| total | {NO_ROWS} | |")
        return lines
    total = sum(row["kind"] == "release" and row["player"] == player and float(row["hull"] or "1") == 0.0
                for row in order_rows)
    if attributed:
        unattributed = total - sum(causes.values())
        lines.append(f"| unattributed | {unattributed} | {per_minute(unattributed, minutes):.2f} |")
    else:
        lines.append(f"| shipLost | {NO_ROWS} | |")
    lines.append(f"| total | {total} | {per_minute(total, minutes):.2f} |")
    return lines


def report(ai_rows, order_rows):
    lines = ["| " + " | ".join(COLUMNS) + " |", "|" + "---|" * len(COLUMNS)]
    tables = []
    for player in ai_players(ai_rows):
        minutes = ai_minutes(ai_rows, player)
        cells = [player, home_mine(ai_rows, player), *churn(ai_rows, order_rows, player, minutes),
                 reinforcement(ai_rows, player), armada_switches(ai_rows, player, minutes),
                 engage_then_lose(ai_rows, player)]
        lines.append("| " + " | ".join(cells) + " |")
        tables += [""] + losses_table(ai_rows, order_rows, player, minutes)
    return "\n".join(lines + tables)


def battle_paths(battle, directory):
    """(_ai.csv, _ai_orders.csv) for a stamp in directory, or for a full path to the _ai.csv."""
    if battle.endswith("_ai.csv"):
        ai_path = pathlib.Path(battle)
    else:
        ai_path = pathlib.Path(directory) / f"Loading_{battle}_ai.csv"
    return ai_path, pathlib.Path(str(ai_path)[:-len("_ai.csv")] + "_ai_orders.csv")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("battle", help="battle stamp like 20261205_145834, or a path to *_ai.csv")
    parser.add_argument("--dir", default=str(DEFAULT_DIR), help="BattleTelemetry directory")
    arguments = parser.parse_args()
    ai_path, orders_path = battle_paths(arguments.battle, arguments.dir)
    if not ai_path.exists():
        parser.error(f"not found: {ai_path}")
    order_rows = list(ai_order_churn.read(orders_path)) if orders_path.exists() else None
    print(report(list(ai_order_churn.read(ai_path)), order_rows))


if __name__ == "__main__":
    main()
