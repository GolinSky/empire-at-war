"""Enemy AI fleet report for one battle: what each AI bought, why, when it landed and how its platforms fared.

Reads BattleTelemetry Loading_<stamp>_ai.csv and, when present, Loading_<stamp>_ai_orders.csv and the battle's
Battle_<stamp>_map.csv (the first map file written within MAP_MAX_DELAY_SECONDS after the loading stamp). Prints per AI
player and per WINDOW_SECONDS window. Rows a log lacks (release builds write fewer kinds) print `n/a (no rows)`.

Job and grade of a unit come from Assets/Settings/Data/AI/FleetJobs/<Faction>FleetJobs.asset (best own grade; the
game's groupRoster row still names the first own job); unit names from the unit definition assets the rows reference.

    python Tools/BattleAudit/fleet_report.py <stamp | path to *_ai.csv> [--dir <BattleTelemetry dir>]
"""
import argparse
import collections
import csv
import datetime
import math
import os
import pathlib
import re
import statistics

DEFAULT_DIR = pathlib.Path(os.environ.get("USERPROFILE", "~")).expanduser() / \
    "AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry"
REPO = pathlib.Path(__file__).resolve().parents[2]
FLEET_JOBS_DIR = REPO / "Assets/Settings/Data/AI/FleetJobs"
UNIT_DEFINITIONS_DIR = REPO / "Assets/Settings/Data"

NO_ROWS = "n/a (no rows)"
WINDOW_SECONDS = 600.0
MAP_MAX_DELAY_SECONDS = 600.0
# A purchase row within this many seconds of a surplusShip, counter-selection or hero row belongs to it (approx path).
APPROX_PATH_SECONDS = 1.0
FACING_OFF_WIDE = 45.0
FACING_OFF_TURNED = 90.0
JOBS = ["Anchor", "CapitalCarrier", "LightCarrier", "Line", "Artillery", "Screen", "BomberStrike", "FighterCover",
        "SuperHeavy", "Support"]
GRADES = ["Quality", "Standard", "Cheap", "LastResort"]
# Flat jobs (FleetJobExtensions.IsFlat) label a unit only when it has no other own job: a Dauntless reads Line, not Support.
FLAT_JOBS = ("Support",)
COMBAT_CATEGORIES = ("Ship",)
EXTRA_PURCHASE_KINDS = ("heroPurchase", "heroShipPurchase", "patrolWingPurchase", "parallelInterceptor")
FIELD = re.compile(r"(\w+)=([^;]*)")
NUMBER = re.compile(r"-?\d+(?:\.\d+)?")


# ---------------------------------------------------------------- input

def fields(row):
    """key=value pairs of a reason column; separators `;` or `; `."""
    return {key: value.strip() for key, value in FIELD.findall(row.get("reason") or "")}


def read_csv(path):
    with open(path, newline="", encoding="utf-8-sig", errors="replace") as stream:
        return list(csv.DictReader(stream))


def number(text, default=0.0):
    try:
        return float(str(text).replace(",", "."))
    except (TypeError, ValueError):
        return default


def point(text):
    """(x, z) of `(x y z)`, `(x, y, z)` or `(x z)`; None when absent."""
    values = [float(value) for value in NUMBER.findall(text or "")]
    return (values[0], values[-1]) if len(values) >= 2 else None


def read_unit_names(directory=UNIT_DEFINITIONS_DIR):
    """{asset guid: unit name} of every ship and squadron definition."""
    names = {}
    for pattern in ("*ShipDefinition.asset", "*SquadronDefinition.asset"):
        for path in pathlib.Path(directory).rglob(pattern):
            key = re.search(r"^  key: (\w+)", path.read_text(encoding="utf-8"), re.M)
            guid = re.search(r"^guid: (\w+)", pathlib.Path(f"{path}.meta").read_text(encoding="utf-8"), re.M)
            names[guid.group(1)] = key.group(1)
    return names


def read_fleet_jobs(directory=FLEET_JOBS_DIR, unit_names=None):
    """{faction: {unit name: "Job:G"}}: the unit's best own grade (first entry on a tie; a flat job only when the unit
    has no other own job), else its first entry. A Gladiator with CapitalCarrier Cheap and Artillery Standard reads
    Artillery:S."""
    unit_names = read_unit_names() if unit_names is None else unit_names
    result = {}
    for path in sorted(pathlib.Path(directory).glob("*FleetJobs.asset")):
        text = path.read_text(encoding="utf-8", errors="replace")
        name = re.search(r"m_Name: (\w+)FleetJobs", text)
        if not name:
            continue
        own, fallback = {}, {}
        # The empty column is {fileID: 0}; Unity wraps a long reference over two lines.
        for job, grade, ship, squadron in re.findall(
                r"- job: (\d+)\s+grade: (\d+)\s+shipDefinition: \{([^}]*)\}\s+squadronDefinition: \{([^}]*)\}", text):
            job_name = JOBS[int(job)] if int(job) < len(JOBS) else job
            grade_name = GRADES[int(grade)] if int(grade) < len(GRADES) else grade
            unit = unit_names[re.search(r"guid: (\w+)", ship + squadron).group(1)]
            label = f"{job_name}:{grade_name[0]}"
            fallback.setdefault(unit, label)
            if grade_name != "LastResort":
                rank = (job_name in FLAT_JOBS, int(grade))
                if unit not in own or rank < own[unit][0]:
                    own[unit] = (rank, label)
        result[name.group(1)] = {**fallback, **{unit: label for unit, (_, label) in own.items()}}
    return result


def battle_paths(battle, directory):
    """(_ai.csv, _ai_orders.csv) for a stamp in directory, or for a full path to the _ai.csv."""
    if battle.endswith("_ai.csv"):
        ai_path = pathlib.Path(battle)
    else:
        ai_path = pathlib.Path(directory) / f"Loading_{battle}_ai.csv"
    return ai_path, pathlib.Path(str(ai_path)[:-len("_ai.csv")] + "_ai_orders.csv")


def find_map(ai_path):
    """The first Battle_<stamp>_map.csv written within MAP_MAX_DELAY_SECONDS after the loading stamp; else None."""
    stamp = re.search(r"(\d{8}_\d{6})_ai\.csv$", ai_path.name)
    if not stamp:
        return None
    start = datetime.datetime.strptime(stamp.group(1), "%Y%m%d_%H%M%S")
    best = None
    for path in ai_path.parent.glob("*_map.csv"):
        found = re.search(r"(\d{8}_\d{6})_map\.csv$", path.name)
        if not found:
            continue
        delay = (datetime.datetime.strptime(found.group(1), "%Y%m%d_%H%M%S") - start).total_seconds()
        if 0 <= delay <= MAP_MAX_DELAY_SECONDS and (best is None or delay < best[0]):
            best = (delay, path)
    return best[1] if best else None


# ---------------------------------------------------------------- helpers

def window_of(time):
    return int(float(time) // WINDOW_SECONDS)


def window_label(window):
    minutes = int(WINDOW_SECONDS // 60)
    return f"{window * minutes:>3}-{window * minutes + minutes:<3} min"


def median_p90(values):
    values = sorted(values)
    if not values:
        return "n/a"
    return f"median {values[len(values) // 2] / 60:.1f} min, p90 {values[int(len(values) * 0.9)] / 60:.1f} min"


def stats(values, unit=""):
    values = sorted(values)
    if not values:
        return "n/a"
    return f"avg {statistics.mean(values):.0f}{unit} max {values[-1]:.0f}{unit}"


def bearing(origin, target):
    """Yaw in degrees from origin to target, 0 = +Z, as the deployment row's facing."""
    return math.degrees(math.atan2(target[0] - origin[0], target[1] - origin[1]))


def angle_off(a, b):
    return abs((a - b + 180.0) % 360.0 - 180.0)


def off_stats(values):
    values = sorted(values)
    if not values:
        return "n/a"
    return (f"n={len(values)} median {values[len(values) // 2]:.0f} deg, "
            f">{FACING_OFF_WIDE:.0f} deg {sum(1 for v in values if v > FACING_OFF_WIDE)}, "
            f">{FACING_OFF_TURNED:.0f} deg {sum(1 for v in values if v > FACING_OFF_TURNED)}")


def counter_text(counter, limit=8):
    return ", ".join(f"{key} {count}" for key, count in counter.most_common(limit)) or "none"


# ---------------------------------------------------------------- purchase paths

def purchase_paths(rows):
    """{row index: path} for combat purchases. The row's path= field when present, else a timing guess + ` approx`."""
    near = collections.defaultdict(set)
    last_pick = None
    paths = {}
    for index, row in enumerate(rows):
        kind, values, time = row["kind"], fields(row), number(row["time"])
        if kind == "surplusShip":
            near["surplus"].add((round(time), values.get("unit")))
        elif kind == "counter-selection":
            near["counter"].add((round(time), values.get("unit")))
        elif kind in EXTRA_PURCHASE_KINDS:
            near["extra"].add((round(time), values.get("unit")))
        elif kind == "fleetPlan" and values.get("reason") == "pick":
            last_pick = values.get("unit")
        elif kind == "purchase" and row["category"] in COMBAT_CATEGORIES:
            if "path" in values:
                paths[index] = values["path"] or "extra"
                continue
            unit = row["unit"]

            def is_near(name):
                return any((round(time) + delta, unit) in near[name] for delta in (-1, 0, 1))
            if is_near("surplus"):
                guess = "surplus"
            elif is_near("extra"):
                guess = "extra"
            elif row.get("counter") not in ("", "0", None) or is_near("counter"):
                guess = "counter"
            elif values.get("critical") == "True":
                guess = "critical"
            elif last_pick is not None and last_pick.endswith(unit):
                guess = "plan"
            else:
                guess = "fallback"
            paths[index] = guess + " approx"
    return paths


# ---------------------------------------------------------------- sections

def purchases_section(rows, jobs, paths, window):
    lines = []
    units = collections.Counter()
    by_path = collections.Counter()
    spent = 0.0
    for index, row in rows:
        if window_of(row["time"]) != window or row["kind"] != "purchase" or row["category"] not in COMBAT_CATEGORIES:
            continue
        label = jobs.get(row["unit"], "none")
        path = paths.get(index, "?")
        units[(row["unit"], label, path)] += 1
        by_path[path] += 1
        spent += number(row["price"])
    if not units:
        return ["  purchases: none"]
    lines.append(f"  purchases: {sum(units.values())} units, {spent:.0f} credits; by path: {counter_text(by_path)}")
    by_job = collections.Counter()
    for (unit, label, path), count in units.items():
        by_job[label] += count
    lines.append(f"    by job:grade: {counter_text(by_job, 12)}")
    for (unit, label, path), count in sorted(units.items(), key=lambda item: (-item[1], item[0])):
        lines.append(f"    {count:>3} x {unit:<26} {label:<18} {path}")
    return lines


def economy_section(rows, window):
    money, income = [], []
    for _, row in rows:
        if row["kind"] == "economy" and window_of(row["time"]) == window:
            values = fields(row)
            if "money" in values:
                money.append(number(values["money"]))
            if "income" in values:
                income.append(number(values["income"]))
    if not money:
        return [f"  bank: {NO_ROWS}"]
    return [f"  bank {stats(money)}; income {stats(income, '/s')}"]


def capacity_section(rows, window):
    waits = [fields(row) for _, row in rows if row["kind"] == "production-wait" and window_of(row["time"]) == window]
    if not waits:
        return [f"  capacity: {NO_ROWS}"]
    capacity = [number(w["capacity"].split("/")[0]) for w in waits if "capacity" in w]
    live = [number(w["live"].split("/")[0]) for w in waits if "live" in w]
    limit = next((w["capacity"].split("/")[1] for w in waits if "capacity" in w), "?")
    live_limit = next((w["live"].split("/")[1] for w in waits if "live" in w), "?")
    reasons = collections.Counter(w.get("reason", "?") for w in waits)
    waited = collections.Counter(w.get("unit", "?") for w in waits if "unit" in w)
    return [f"  capacity (production-wait rows {len(waits)}): purchase {stats(capacity)} / {limit}, "
            f"live {stats(live)} / {live_limit}",
            f"    wait reasons: {counter_text(reasons)}; waiting for: {counter_text(waited, 5)}"]


def landing_matches(rows):
    """[(purchase time, landing time or None, deployment fields or None, unit)] per combat purchase, in order."""
    bought = collections.defaultdict(list)
    landed = collections.defaultdict(list)
    for _, row in rows:
        if row["kind"] == "purchase" and row["category"] in COMBAT_CATEGORIES:
            bought[row["unit"]].append(number(row["time"]))
        elif row["kind"] == "deployment":
            values = fields(row)
            if "unit" in values:
                landed[values["unit"]].append((number(row["time"]), values))
    matches = []
    for unit, times in bought.items():
        for index, time in enumerate(times):
            land = landed[unit][index] if index < len(landed[unit]) else (None, None)
            matches.append((time, land[0], land[1], unit))
    return matches


def landing_section(matches, window):
    waits = []
    since = []
    orders = collections.Counter()
    for bought, landed, values, _ in matches:
        if landed is None or window_of(landed) != window:
            continue
        waits.append(landed - bought)
        if "sincePurchase" in values:
            since.append(number(values["sincePurchase"]))
        if "order" in values:
            orders[values["order"]] += 1
    if not waits:
        return ["  landings: none"]
    lines = [f"  landings: {len(waits)}; purchase -> landing {median_p90(waits)} (matched by unit order)"]
    lines.append(f"    sincePurchase field: {median_p90(since) if since else NO_ROWS}; "
                 f"landing order: {counter_text(orders) if orders else NO_ROWS}")
    return lines


def facing_from_rows(rows):
    """{anchor: [degrees off]} from deployment facing/faceAt; empty when the rows lack them."""
    result = collections.defaultdict(list)
    for _, row in rows:
        if row["kind"] != "deployment":
            continue
        values = fields(row)
        if "facing" not in values or values.get("faceAt", "none") == "none" or "spawn" not in values:
            continue
        spawn, target = point(values["spawn"]), point(values["faceAt"])
        if spawn is None or target is None or math.hypot(target[0] - spawn[0], target[1] - spawn[1]) < 1.0:
            continue
        key = values.get("anchor", "?") + ("/home" if values.get("homeDefense") == "True" else "")
        result[key].append(angle_off(number(values["facing"]), bearing(spawn, target)))
    return result


def facing_from_orders(rows, order_rows):
    """{anchor: [degrees off]}: first logged heading of each landed ship against its flank enemy or rally point."""
    starts = collections.defaultdict(list)
    first_heading = {}
    for row in order_rows:
        entity = row.get("entityId")
        if row.get("kind") == "start":
            starts[row.get("player")].append(row)
        elif entity not in first_heading and row.get("heading") not in (None, "", "0"):
            first_heading[entity] = number(row["heading"])
    flanks = [(number(row["time"]), row["player"], fields(row)) for _, row in rows
              if row["kind"] == "spawnAttempt" and "wave=" in (row.get("reason") or "")]
    result = collections.defaultdict(list)
    for _, row in rows:
        if row["kind"] != "deployment":
            continue
        values = fields(row)
        spawn = point(values.get("spawn"))
        if spawn is None:
            continue
        time = number(row["time"])
        start = next((s for s in starts[row["player"]]
                      if abs(number(s.get("timeScaledSinceStartup")) - time) <= 1.0 and
                      abs(number(s.get("x")) - spawn[0]) < 2 and abs(number(s.get("z")) - spawn[1]) < 2), None)
        if start is None or start.get("entityId") not in first_heading:
            continue
        flank = next((f for f in flanks if f[1] == row["player"] and abs(f[0] - time) <= 1.0 and
                      f[2].get("found") == "True"), None)
        target = point(flank[2].get("enemyAt")) if flank else point(values.get("rally"))
        if target is None or math.hypot(target[0] - spawn[0], target[1] - spawn[1]) < 1.0:
            continue
        key = values.get("anchor", "?") + ("/home" if values.get("homeDefense") == "True" else "")
        result[key].append(angle_off(first_heading[start["entityId"]], bearing(spawn, target)))
    return result


def facing_section(rows, order_rows):
    offsets = facing_from_rows(rows)
    source = "deployment facing vs faceAt"
    if not offsets and order_rows:
        offsets = facing_from_orders(rows, order_rows)
        source = "first heading in _ai_orders.csv vs flank enemy or rally point"
    if not offsets:
        return [f"  spawn heading: {NO_ROWS}"]
    lines = [f"  spawn heading against its target ({source}):"]
    for key, values in sorted(offsets.items(), key=lambda item: -len(item[1])):
        lines.append(f"    {key:<26} {off_stats(values)}")
    return lines


def plan_section(rows, window):
    plan = [fields(row) for _, row in rows if row["kind"] == "fleetPlan" and window_of(row["time"]) == window]
    if not plan:
        return [f"  fleet plan: {NO_ROWS}"]
    tiers = collections.Counter(values.get("tier", "?") for values in plan)
    waves = [int(number(values.get("wave"), 0)) for values in plan]
    picks = collections.Counter(f"{values.get('job')}:{values.get('grade', '?')[:1]}:{values.get('unit')}"
                                for values in plan if values.get("reason") == "pick" and values.get("kept") == "False")
    have_want = re.sub(r"x[\d.]+", "", plan[-1].get("deficits", "")).rstrip(",")
    return [f"  fleet plan: rows {len(plan)}, tiers {counter_text(tiers)}, wave {min(waves)}..{max(waves)}",
            f"    have/want at window end: {have_want}",
            f"    new picks: {counter_text(picks, 10)}"]


def rows_section(rows, window, kind, title, key_fields):
    found = [fields(row) for _, row in rows if row["kind"] == kind and window_of(row["time"]) == window]
    if not found:
        return []
    counts = collections.Counter("/".join(values.get(key, "?") for key in key_fields) for values in found)
    return [f"  {title} ({kind}, {len(found)} rows): {counter_text(counts, 8)}"]


def roster_section(rows, window):
    rosters = {}
    for _, row in rows:
        if row["kind"] == "groupRoster" and window_of(row["time"]) == window:
            values = fields(row)
            rosters[values.get("group", "?")] = values
    if not rosters:
        return []
    lines = ["  group roster at window end (groupRoster):"]
    for group, values in sorted(rosters.items()):
        lines.append(f"    group {group} {values.get('kind', '?')} {values.get('state', '?')} "
                     f"ships {values.get('ships', '?')}: {values.get('jobs', '')}")
    return lines


def platform_section(rows, map_info):
    lines = ["  platforms (whole battle):"]
    deferred = [(row, fields(row)) for _, row in rows if row["kind"] == "placementDeferred"]
    if deferred:
        by_request = collections.Counter(f"{values.get('request')}/{values.get('reason')}" for _, values in deferred)
        per_window = collections.Counter(window_of(row["time"]) for row, _ in deferred)
        lines.append(f"    placementDeferred {len(deferred)} rows; per window "
                     f"{', '.join(f'{window_label(w).strip()}: {n}' for w, n in sorted(per_window.items()))}")
        lines.append(f"      by request/reason: {counter_text(by_request, 8)}")
    else:
        lines.append(f"    placementDeferred: {NO_ROWS}")
    blocked = [fields(row) for _, row in rows if row["kind"] == "defensePlacementBlocked"]
    if blocked:
        totals = collections.Counter()
        for values in blocked:
            for key in ("candidates", "outOfBounds", "notVisible", "blocked", "excluded", "unsafe", "occupied",
                        "destroyed", "hazard", "exclusionArea"):
                if key in values:
                    totals[key] += int(number(values[key]))
        split = " ".join(f"{key}={totals[key]}" for key in ("destroyed", "hazard", "exclusionArea") if key in totals)
        lines.append(f"    defensePlacementBlocked {len(blocked)} rows: " +
                     " ".join(f"{key}={totals[key]}" for key in ("candidates", "outOfBounds", "notVisible", "blocked",
                                                                  "excluded", "unsafe", "occupied")) +
                     f"; excluded split: {split or NO_ROWS}")
    else:
        lines.append(f"    defensePlacementBlocked: {NO_ROWS}")
    dropped = [fields(row) for _, row in rows if row["kind"] == "platformPlaceDropped"]
    lines.append("    platformPlaceDropped: " + (
        "; ".join(f"{v.get('place')} {v.get('at')} cause={v.get('cause')}" for v in dropped[:8]) if dropped else NO_ROWS))
    placed = [fields(row) for _, row in rows if row["kind"] == "placement"]
    if placed:
        lines.append(f"    placements by source: {counter_text(collections.Counter(v.get('source', '?') for v in placed))}")
    else:
        lines.append(f"    placements: {NO_ROWS}")
    if map_info is not None:
        lines.append(f"    map: {map_info}")
    return lines


def read_map(path):
    """One line: hazard count and capturable zones whose center lies inside a hazard's bounds."""
    if path is None:
        return f"{NO_ROWS} (no _map.csv)"
    zones, hazards = [], []
    with open(path, newline="", encoding="utf-8-sig", errors="replace") as stream:
        for row in csv.reader(stream):
            if len(row) < 9:
                continue
            if row[0] == "zone":
                zones.append((row[1], row[6], number(row[7]), number(row[8])))
            elif row[0] == "hazard":
                size = re.search(r"size=([\d.]+)x([\d.]+)", row[9] if len(row) > 9 else "")
                if size:
                    hazards.append((number(row[7]), number(row[8]), float(size.group(1)), float(size.group(2))))
    inside = [zone_id for zone_id, kind, x, z in zones if kind == "capturable" and
              any(abs(x - hx) <= w / 2 and abs(z - hz) <= h / 2 for hx, hz, w, h in hazards)]
    return (f"{path.name}: hazards {len(hazards)}, capturable zones inside a hazard's bounds: "
            f"{', '.join(inside) if inside else 'none'}")


# ---------------------------------------------------------------- report

def report(ai_rows, order_rows=None, fleet_jobs=None, map_info=None):
    fleet_jobs = fleet_jobs if fleet_jobs is not None else {}
    indexed = list(enumerate(ai_rows))
    paths = purchase_paths(ai_rows)
    players = sorted({(row["player"], row["faction"]) for row in ai_rows
                      if row["kind"] == "purchase" and row["category"] in COMBAT_CATEGORIES})
    if not players:
        return f"No AI purchase rows: {NO_ROWS}"
    end = max(number(row["time"]) for row in ai_rows)
    lines = [f"Battle length {end / 60:.0f} min; AIs: {', '.join(f'{p} {f}' for p, f in players)}"]
    for player, faction in players:
        rows = [(index, row) for index, row in indexed if row["player"] == player]
        jobs = fleet_jobs.get(faction, {})
        own_orders = [row for row in order_rows if row.get("player") == player] if order_rows else None
        matches = landing_matches(rows)
        never = collections.Counter(unit for _, landed, _, unit in matches if landed is None)
        lines += ["", f"##### {player} {faction}" + ("" if jobs else " (no FleetJobs asset found: jobs = none)")]
        for window in range(window_of(end) + 1):
            lines.append(f" {window_label(window)}")
            lines += purchases_section(rows, jobs, paths, window)
            lines += economy_section(rows, window)
            lines += capacity_section(rows, window)
            lines += landing_section(matches, window)
            lines += plan_section(rows, window)
            lines += rows_section(rows, window, "fallbackJobFull", "fallback skipped a full job",
                                  ("unit", "job"))
            lines += rows_section(rows, window, "landingHeldForStronger", "landing held for a stronger ship",
                                  ("unit", "waitingFor"))
            lines += roster_section(rows, window)
        lines.append(f"  bought but never landed: {sum(never.values())} ({counter_text(never, 8)})")
        lines += facing_section(rows, own_orders)
        lines += platform_section(rows, map_info)
        for kind in ("fallbackJobFull", "landingHeldForStronger", "groupRoster"):
            if not any(row["kind"] == kind for _, row in rows):
                lines.append(f"  {kind}: {NO_ROWS}")
    return "\n".join(lines)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("battle", help="battle stamp like 20261208_015149, or a path to *_ai.csv")
    parser.add_argument("--dir", default=str(DEFAULT_DIR), help="BattleTelemetry directory")
    arguments = parser.parse_args()
    ai_path, orders_path = battle_paths(arguments.battle, arguments.dir)
    if not ai_path.exists():
        parser.error(f"not found: {ai_path}")
    order_rows = read_csv(orders_path) if orders_path.exists() else None
    print(report(read_csv(ai_path), order_rows, read_fleet_jobs(), read_map(find_map(ai_path))))


if __name__ == "__main__":
    main()
