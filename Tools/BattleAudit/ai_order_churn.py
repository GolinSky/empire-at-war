"""Enemy AI order churn per battle, as one markdown table row per battle.

Reads BattleTelemetry *_ai_orders.csv and, when present, the *_ai.csv beside it.

An AI order is a `kind=issued` row with `issuer=executor`. `attackMove`, `attackLeg`, `attackHold`,
`plan`, `turn` and `settle` rows are ship-internal steps and never count. `kept` rows are orders the AI
asked for and AiOrderDeduplicator refused (`kept=dwell`, `kept=engaged`); they repeat every decision
cycle while the AI keeps asking, so they count attempts.

    python Tools/BattleAudit/ai_order_churn.py <ai_orders.csv>... [--min-minutes 5]
"""
import argparse
import collections
import csv
import pathlib
import re
import statistics

AI_ISSUER = "executor"
MERGE_SECONDS = 0.05   # one order logged twice
GOAL_GRID = 300.0      # destinations inside one grid cell are the same goal
EARLY_SECONDS = 10.0   # EnemyTargetCommitment.MIN_TARGET_SECONDS
FIELD = re.compile(r"(\w+)=([^;]*)")

COLUMNS = ["battle", "min", "AIs", "ships", "orders/ship-min", "median gap s", "<2 s", "<5 s", "same goal",
           "A-B-A", "kept dwell/ship-min", "kept engaged/ship-min", "state switches/AI-min",
           "objective switches/AI-min", "early switches", "switches by domain"]


def order_metrics(rows):
    """Metrics from *_ai_orders.csv rows (dicts). None when the battle has no AI order."""
    first, last = {}, {}
    orders = collections.defaultdict(list)
    kept = collections.Counter()
    kept_ships = set()
    for row in rows:
        time = float(row["timeScaledSinceStartup"])
        ship = (row["player"], row["entityId"])
        first.setdefault(ship, time)
        last[ship] = time
        if row["kind"] == "issued" and row.get("issuer") == AI_ISSUER:
            goal = (row["order"], row["targetId"], round(float(row["destinationX"]) / GOAL_GRID),
                    round(float(row["destinationZ"]) / GOAL_GRID))
            orders[ship].append((time, goal))
        elif row["kind"] == "kept":
            kept["dwell" if "kept=dwell" in row["reason"] else "engaged"] += 1
            kept_ships.add(ship)
    if not orders:
        return None
    gaps, same, flips, count = [], 0, 0, 0
    for sequence in orders.values():
        sequence.sort()
        merged = [sequence[0]]
        for entry in sequence[1:]:
            if entry[0] - merged[-1][0] >= MERGE_SECONDS:
                merged.append(entry)
        count += len(merged)
        for i in range(1, len(merged)):
            gaps.append(merged[i][0] - merged[i - 1][0])
            same += merged[i][1] == merged[i - 1][1]
            flips += i >= 2 and merged[i][1] == merged[i - 2][1] and merged[i][1] != merged[i - 1][1]
    ai_ships = set(orders) | kept_ships
    ship_minutes = sum(last[ship] - first[ship] for ship in ai_ships) / 60.0
    share = (lambda number: number / len(gaps)) if gaps else (lambda number: float("nan"))
    return {
        "minutes": (max(last.values()) - min(first.values())) / 60.0,
        "players": {ship[0] for ship in orders},
        "ships": len(ai_ships),
        "orders_per_ship_minute": count / ship_minutes if ship_minutes > 0 else float("nan"),
        "median_gap": statistics.median(gaps) if gaps else float("nan"),
        "under_2": share(sum(gap < 2 for gap in gaps)),
        "under_5": share(sum(gap < 5 for gap in gaps)),
        "same_goal": share(same),
        "flips": share(flips),
        "kept_dwell": kept["dwell"] / ship_minutes if ship_minutes > 0 else float("nan"),
        "kept_engaged": kept["engaged"] / ship_minutes if ship_minutes > 0 else float("nan"),
    }


def switch_metrics(rows):
    """State and objective switches from *_ai.csv rows (dicts)."""
    states, objectives, early = 0, 0, 0
    domains = collections.Counter()
    for row in rows:
        fields = {key: value.strip() for key, value in FIELD.findall(row["reason"])}
        if row["kind"] == "stateSwitch" and fields.get("from") != "none":
            states += 1
        elif row["kind"] == "objectiveSwitch":
            objectives += 1
            domains[fields.get("domain", "?")] += 1
            early += fields.get("cause") == "better" and float(fields.get("heldSeconds", "0")) < EARLY_SECONDS
    return {"states": states, "objectives": objectives, "early": early, "domains": domains}


def read(path):
    with open(path, newline="", encoding="utf-8-sig", errors="replace") as stream:
        yield from csv.DictReader(stream)


def battle_row(orders_path, min_minutes):
    """Table cells for one battle; None when it has no AI order or is shorter than min_minutes."""
    orders = order_metrics(read(orders_path))
    if orders is None or orders["minutes"] < min_minutes:
        return None
    name = pathlib.Path(orders_path).name.replace("_ai_orders.csv", "")
    cells = [name, f"{orders['minutes']:.1f}", str(len(orders["players"])), str(orders["ships"]),
             f"{orders['orders_per_ship_minute']:.2f}", f"{orders['median_gap']:.1f}", f"{orders['under_2']:.0%}",
             f"{orders['under_5']:.0%}", f"{orders['same_goal']:.0%}", f"{orders['flips']:.0%}",
             f"{orders['kept_dwell']:.2f}", f"{orders['kept_engaged']:.2f}"]
    ai_path = pathlib.Path(str(orders_path).replace("_ai_orders.csv", "_ai.csv"))
    if not ai_path.exists():
        return cells + ["n/a"] * 4
    switches = switch_metrics(read(ai_path))
    ai_minutes = len(orders["players"]) * orders["minutes"]
    domains = " ".join(f"{domain}:{number}" for domain, number in sorted(switches["domains"].items()))
    return cells + [f"{switches['states'] / ai_minutes:.2f}", f"{switches['objectives'] / ai_minutes:.2f}",
                    str(switches["early"]), domains or "-"]


def report(paths, min_minutes):
    lines = ["| " + " | ".join(COLUMNS) + " |", "|" + "---|" * len(COLUMNS)]
    for path in paths:
        cells = battle_row(path, min_minutes)
        if cells is not None:
            lines.append("| " + " | ".join(cells) + " |")
    return "\n".join(lines)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("orders", nargs="+", help="*_ai_orders.csv files")
    parser.add_argument("--min-minutes", type=float, default=5.0, help="skip shorter battles")
    arguments = parser.parse_args()
    print(report(arguments.orders, arguments.min_minutes))
