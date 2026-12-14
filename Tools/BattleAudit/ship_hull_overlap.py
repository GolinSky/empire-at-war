"""Hull-box overlap audit with one cause per overlap episode (plan: TODOs/Features/Ship_Speed_Planning_SIPP, F0).

Usage: python ship_hull_overlap.py <Loading_*_ai_orders.csv>... [--json]

Hulls are boxes `HullHalfLength` x `HullHalfWidth` (ShipData) at the logged heading, on the ship's own height span.
Positions every 1 s, interpolated between a ship's rows (gap <= 6.5 s). Episode = one pair overlapping with gaps <= 2 s.
Beside each log, `<stem>_avoidance_holds.csv` (the planner's "no safe timing" rows) is read when present: its clock is
matched to the order log by position, its ship ids by position at that time.

Cause of an episode, first match wins (state at its first second):
  sameDestination   the two destinations are closer than the hulls are wide, or one lies inside the standing hull
  standingMate      the planner named the partner as a standing hull; both got their last order in the same instant
  standingHull      the planner named the partner as a standing hull (other order or player)
  movingHull        the planner named the partner as a moving hull
  flyingMates       never named; both got their last order in the same instant
  other             never named
"""
import bisect
import collections
import csv
import json
import math
import pathlib
import re
import statistics
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
SHIP_DATA = ROOT / "Assets" / "Settings" / "Data" / "Ship"
MAX_GAP = 6.5
EPISODE_GAP = 2
DEEP = 0.5
MATCH_DISTANCE = 8.0
CLOCK_CELL = 20.0
CLOCK_BIN = 0.5
CLOCK_SAMPLES = 300
RANK_AGREEMENT = 0.95
NAMED_BEFORE = 25.0
SAME_ORDER_SECONDS = 0.02
HIT_WINDOW = 40
REBUILD_WINDOW = 0.6
CAUSES = ("sameDestination", "standingMate", "standingHull", "movingHull", "flyingMates", "other")


def _field(text, name):
    match = re.search(r"^\s*(?:<%s>k__BackingField|%s):\s*(.+)$" % (name, name), text, re.MULTILINE)
    return match.group(1).strip() if match else None


def load_hulls(ship_data=SHIP_DATA):
    """shipType -> (half length, half width, hull bottom, hull top)."""
    hulls = {}
    for asset in ship_data.rglob("*ShipData.asset"):
        text = asset.read_text(encoding="utf-8")
        values = [_field(text, name) for name in ("HullHalfLength", "HullHalfWidth", "HullBottom", "HullTop")]
        if None not in values:
            hulls[asset.stem.replace("ShipData", "")] = tuple(float(value) for value in values)
    return hulls


def read_ships(rows, hulls):
    """entity -> its rows as dicts, time order. Movement: Phase;queued;inQueue;braking;failed;destX;destZ;speed."""
    ships = collections.defaultdict(list)
    for row in rows:
        movement = row.get("movement", "").split(";")
        if row["shipType"] not in hulls or len(movement) < 8:
            continue
        ships[row["entityId"]].append({
            "t": float(row["timeScaledSinceStartup"]), "x": float(row["x"]), "z": float(row["z"]),
            "y": float(row.get("y") or 0.0), "heading": float(row.get("heading") or 0.0),
            "moving": row["moving"] == "1", "type": row["shipType"], "player": row["player"], "kind": row["kind"],
            "order": row["order"], "reason": row["reason"], "destination": (float(movement[5]), float(movement[6]))})
    for samples in ships.values():
        samples.sort(key=lambda sample: sample["t"])
    return ships


def ship_seconds(ships):
    """second -> entity -> state, interpolated between consecutive rows of each ship."""
    grid = collections.defaultdict(dict)
    for entity, samples in ships.items():
        for a, b in zip(samples, samples[1:]):
            gap = b["t"] - a["t"]
            if gap <= 0 or gap > MAX_GAP:
                continue
            for second in range(math.ceil(a["t"]), math.floor(b["t"]) + 1):
                f = (second - a["t"]) / gap
                turn = (b["heading"] - a["heading"] + 180.0) % 360.0 - 180.0
                state = dict(a)
                state.update(x=a["x"] + (b["x"] - a["x"]) * f, z=a["z"] + (b["z"] - a["z"]) * f,
                             y=a["y"] + (b["y"] - a["y"]) * f, heading=a["heading"] + turn * f)
                grid[second][entity] = state
    return grid


def _corners(state, hull, pad=0.0):
    angle = math.radians(state["heading"])
    forward = (math.sin(angle), math.cos(angle))
    right = (forward[1], -forward[0])
    half_length, half_width = hull[0] + pad, hull[1] + pad
    points = [(state["x"] + forward[0] * a * half_length + right[0] * b * half_width,
               state["z"] + forward[1] * a * half_length + right[1] * b * half_width)
              for a, b in ((1, 1), (1, -1), (-1, -1), (-1, 1))]
    return points, (forward, right)


def box_overlap(a, b, hulls):
    """Penetration depth of the two hull boxes (separating axes); 0 = apart."""
    corners_a, axes_a = _corners(a, hulls[a["type"]])
    corners_b, axes_b = _corners(b, hulls[b["type"]])
    depth = math.inf
    for axis in axes_a + axes_b:
        on_a = [point[0] * axis[0] + point[1] * axis[1] for point in corners_a]
        on_b = [point[0] * axis[0] + point[1] * axis[1] for point in corners_b]
        overlap = min(max(on_a), max(on_b)) - max(min(on_a), min(on_b))
        if overlap <= 0:
            return 0.0
        depth = min(depth, overlap)
    return depth


def _spans_overlap(a, b, hulls):
    hull_a, hull_b = hulls[a["type"]], hulls[b["type"]]
    return a["y"] + hull_a[2] < b["y"] + hull_b[3] and b["y"] + hull_b[2] < a["y"] + hull_a[3]


def overlapping_pairs(grid, hulls):
    """(entity, entity) -> [(second, depth, first state, second state)], ids in numeric order."""
    pairs = collections.defaultdict(list)
    for second, states in grid.items():
        items = list(states.items())
        for i, (first_id, a) in enumerate(items):
            reach_a = hulls[a["type"]][0] + hulls[a["type"]][1]
            for second_id, b in items[i + 1:]:
                reach = reach_a + hulls[b["type"]][0] + hulls[b["type"]][1]
                if abs(a["x"] - b["x"]) > reach or abs(a["z"] - b["z"]) > reach or not _spans_overlap(a, b, hulls):
                    continue
                depth = box_overlap(a, b, hulls)
                if depth <= 0:
                    continue
                if int(first_id) < int(second_id):
                    pairs[(first_id, second_id)].append((second, depth, a, b))
                else:
                    pairs[(second_id, first_id)].append((second, depth, b, a))
    return pairs


def episodes(pairs):
    """[((entity, entity), [samples])]: runs of one pair with gaps <= EPISODE_GAP seconds."""
    result = []
    for pair, samples in pairs.items():
        samples.sort(key=lambda sample: sample[0])
        run = [samples[0]]
        for sample in samples[1:]:
            if sample[0] - run[-1][0] <= EPISODE_GAP:
                run.append(sample)
            else:
                result.append((pair, run))
                run = [sample]
        result.append((pair, run))
    return result


def read_holds(rows):
    """[(time, ship id, x, z, {blocker ship id: 'f' standing | 'm' moving})] from _avoidance_holds.csv rows."""
    holds = []
    for row in rows:
        blockers = {int(match.group(1)): match.group(2) for match in re.finditer(r"(\d+)([fm])", row["reason"])}
        holds.append((float(row["time"]), int(row["shipId"]), float(row["x"]), float(row["z"]), blockers))
    return holds


def clock_offset(holds, grid):
    """Seconds to add to hold-log time to get order-log time: the offset most hold rows find a ship at their spot."""
    if not holds:
        return 0.0
    cells = collections.defaultdict(list)
    for second, states in grid.items():
        for state in states.values():
            cells[(int(state["x"] // CLOCK_CELL), int(state["z"] // CLOCK_CELL))].append((second, state))
    votes = collections.Counter()
    for time, _, x, z, _ in holds[::max(1, len(holds) // CLOCK_SAMPLES)]:
        cell = (int(x // CLOCK_CELL), int(z // CLOCK_CELL))
        for dx in (-1, 0, 1):
            for dz in (-1, 0, 1):
                for second, state in cells.get((cell[0] + dx, cell[1] + dz), ()):
                    if abs(state["x"] - x) < MATCH_DISTANCE and abs(state["z"] - z) < MATCH_DISTANCE:
                        votes[round((second - time) / CLOCK_BIN)] += 1
    if not votes:
        return 0.0
    # A hold row matches the grid seconds on either side of it: score a bin with its neighbours, and of equal bins
    # (a ship that barely moves matches many seconds) take the middle one.
    def score(key):
        return votes[key] + votes[key + 1] + votes[key - 1]

    top = max(score(key) for key in votes)
    best = sorted(key for key in votes if score(key) == top)
    return best[len(best) // 2] * CLOCK_BIN


def named_by_planner(holds, grid, offset, spawned):
    """entity -> [(order-log time, {blocker entity: letter})]; ship ids resolved by position at that time.
    spawned: every ship entity id of the log."""
    votes = collections.defaultdict(collections.Counter)
    for time, ship, x, z, _ in holds:
        for entity, state in grid.get(round(time + offset), {}).items():
            if abs(state["x"] - x) < MATCH_DISTANCE and abs(state["z"] - z) < MATCH_DISTANCE:
                votes[ship][entity] += 1
    entity_of = {ship: counts.most_common(1)[0][0] for ship, counts in votes.items()}
    known = len(entity_of)
    # Ship ids are the ships' spawn rank (0-based, by entity id). When the ships matched by position agree with that
    # (a ship flying beside another can be matched to its neighbour), the rank also names the blockers that never
    # reported themselves.
    ranked = sorted(spawned, key=int)
    agree = sum(1 for ship, entity in entity_of.items() if ship < len(ranked) and ranked[ship] == entity)
    if entity_of and agree >= RANK_AGREEMENT * len(entity_of):
        entity_of = dict(enumerate(ranked))
    named = collections.defaultdict(list)
    for time, ship, _, _, blockers in holds:
        if ship not in entity_of:
            continue
        resolved = {entity_of[blocker]: letter for blocker, letter in blockers.items() if blocker in entity_of}
        named[entity_of[ship]].append((time + offset, resolved))
    return named, known


def _last_issue(issued, entity, time):
    times = issued.get(entity, ())
    index = bisect.bisect(times, time + 0.01)
    return times[index - 1] if index else None


def _same_order(issued, ships, a, b, time):
    first, second = _last_issue(issued, a, time), _last_issue(issued, b, time)
    return (first is not None and second is not None and abs(first - second) < SAME_ORDER_SECONDS and
            ships[a][0]["player"] == ships[b][0]["player"])


def _inside(point, state, hull):
    angle = math.radians(state["heading"])
    forward = (math.sin(angle), math.cos(angle))
    dx, dz = point[0] - state["x"], point[1] - state["z"]
    return abs(dx * forward[0] + dz * forward[1]) <= hull[0] and abs(dx * forward[1] - dz * forward[0]) <= hull[1]


def _destination(state):
    return state["destination"] if state["moving"] else (state["x"], state["z"])


def cause(pair, run, ships, hulls, named, issued):
    """One of CAUSES for an episode (see the module text)."""
    start, _, a, b = run[0]
    width_a, width_b = hulls[a["type"]][1], hulls[b["type"]][1]
    da, db = _destination(a), _destination(b)
    gap = math.hypot(da[0] - db[0], da[1] - db[1])
    if (gap < min(width_a, width_b) or (a["moving"] and b["moving"] and gap < width_a + width_b) or
            (a["moving"] and not b["moving"] and _inside(da, b, hulls[b["type"]])) or
            (b["moving"] and not a["moving"] and _inside(db, a, hulls[a["type"]]))):
        return "sameDestination"
    letters = ""
    for me, other in (pair, pair[::-1]):
        for time, blockers in named.get(me, ()):
            if start - NAMED_BEFORE <= time <= start + len(run) and other in blockers:
                letters += blockers[other]
    mates = _same_order(issued, ships, pair[0], pair[1], start)
    if "f" in letters:
        return "standingMate" if mates else "standingHull"
    if letters:
        return "movingHull"
    return "flyingMates" if mates else "other"


def analyse(rows, hulls, hold_rows=()):
    ships = read_ships(rows, hulls)
    grid = ship_seconds(ships)
    pairs = overlapping_pairs(grid, hulls)
    runs = episodes(pairs)
    holds = read_holds(hold_rows)
    offset = clock_offset(holds, grid)
    named, resolved = named_by_planner(holds, grid, offset, ships)
    issued = {entity: [sample["t"] for sample in samples if sample["kind"] == "issued"]
              for entity, samples in ships.items()}
    causes = collections.Counter()
    cause_episodes = collections.Counter()
    for pair, run in runs:
        name = cause(pair, run, ships, hulls, named, issued)
        causes[name] += len(run)
        cause_episodes[name] += 1
    ship_total = sum(len(states) for states in grid.values())
    pair_total = sum(len(samples) for samples in pairs.values())
    deep = sum(1 for samples in pairs.values() for _, depth, a, b in samples
               if depth > DEEP * min(hulls[a["type"]][1], hulls[b["type"]][1]))
    durations = sorted(len(run) for _, run in runs)
    overlapped = {(a, b, sample[0]) for (a, b), samples in pairs.items() for sample in samples}
    return {
        "shipSeconds": ship_total, "pairSeconds": pair_total, "pairs": len(pairs), "episodes": len(runs),
        "pairSecondsPer1000ShipSeconds": round(1000.0 * pair_total / ship_total, 1) if ship_total else None,
        "deepShare": _share(deep, pair_total),
        "episodeSeconds": {"median": statistics.median(durations) if durations else 0,
                           "p90": durations[int(len(durations) * 0.9)] if durations else 0,
                           "max": durations[-1] if durations else 0},
        "sameOwnerShare": _share(sum(1 for samples in pairs.values() for _, _, a, b in samples
                                     if a["player"] == b["player"]), pair_total),
        "causes": {name: {"pairSeconds": causes[name], "share": _share(causes[name], pair_total),
                          "episodes": cause_episodes[name]} for name in CAUSES},
        "planner": _planner(ships, named, overlapped, offset, resolved, len(holds)),
        "rebuildNotes": _rebuild_notes(ships, named),
    }


def _share(part, whole):
    return round(100.0 * part / whole, 1) if whole else None


def _planner(ships, named, overlapped, offset, resolved, rows):
    """What followed "standing hull, no safe timing": hull overlap within HIT_WINDOW s, and rebuild churn."""
    events = hits = 0
    last = {}
    for entity, entries in named.items():
        for time, blockers in entries:
            for blocker, letter in blockers.items():
                key = (entity, blocker)
                fresh = key not in last or time - last[key] >= 10.0
                last[key] = time
                if letter != "f" or not fresh:
                    continue
                events += 1
                first, second = sorted((entity, blocker), key=int)
                hits += any((first, second, tick) in overlapped for tick in range(int(time), int(time) + HIT_WINDOW))
    plans = rebuilds = 0
    for entity, samples in ships.items():
        times = [time for time, _ in named.get(entity, ())]
        for sample in samples:
            if sample["kind"] != "plan":
                continue
            plans += 1
            index = bisect.bisect(times, sample["t"])
            if "preserve=1" in sample["reason"] and index and sample["t"] - times[index - 1] < REBUILD_WINDOW:
                rebuilds += 1
    return {"noTimingRows": rows, "clockOffset": offset, "shipsResolved": resolved,
            "standingHullEvents": events, "standingHullEventsOverlapped": _share(hits, events),
            "plans": plans, "rebuildsAfterNoTiming": rebuilds, "rebuildShareOfPlans": _share(rebuilds, plans)}


def _rebuild_notes(ships, named):
    """Outcome of the rebuilds asked after a no-timing row, from the plan row's ships= field (written since F0)."""
    outcomes = collections.Counter()
    drops = collections.Counter()
    for entity, samples in ships.items():
        times = [time for time, _ in named.get(entity, ())]
        for sample in samples:
            index = bisect.bisect(times, sample["t"]) if sample["kind"] == "plan" else 0
            if not index or sample["t"] - times[index - 1] >= REBUILD_WINDOW:
                continue
            match = re.search(r"ships=(\S+)", sample["reason"])
            if match is None or match.group(1) == "none":
                outcomes["notLogged" if match is None else "noShips"] += 1
                continue
            head, *rest = match.group(1).split(";")
            outcomes[head.split("/")[-1]] += 1
            for item in rest:
                name, _, value = item.partition("=")
                drops[name] += int(value or 0)
    return {"outcomes": dict(outcomes), "dropped": dict(drops)}


def holds_path(log_path):
    path = pathlib.Path(log_path)
    return path.with_name(path.name.replace("_ai_orders.csv", "_avoidance_holds.csv"))


def main(arguments):
    as_json = "--json" in arguments
    paths = [argument for argument in arguments if argument != "--json"]
    if not paths:
        print(__doc__)
        return 2
    hulls = load_hulls()
    results = {}
    for path in paths:
        hold_rows = []
        if holds_path(path).exists():
            with open(holds_path(path), encoding="utf-8", errors="ignore") as stream:
                hold_rows = list(csv.DictReader(stream))
        with open(path, encoding="utf-8", errors="ignore") as stream:
            results[pathlib.Path(path).name] = analyse(csv.DictReader(stream), hulls, hold_rows)
    if as_json:
        print(json.dumps(results, indent=2))
        return 0
    for name, result in results.items():
        print(name)
        for key, value in result.items():
            if key == "causes":
                print("  causes:")
                for cause_name, numbers in value.items():
                    print(f"    {cause_name}: {numbers['pairSeconds']} s, {numbers['share']} %, "
                          f"{numbers['episodes']} episodes")
            else:
                print(f"  {key}: {value}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
