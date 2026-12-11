"""Ship overlap audit on each ship's own height layer (plan: TODOs/Features/Ship_Height_Avoidance, A0).

Usage: python ship_overlap.py <Loading_*_ai_orders.csv>... [--json]

Positions every 1 s, interpolated between a ship's rows (gap <= 6.5 s); flying = the earlier row says moving.
A pair overlaps when center distance < 0.9 x (r1 + r2) navigation radii and the real hull spans overlap; deep = < 0.5.
Hull span = live `y` (when the log has the column) or the tier height, plus HullBottom / HullTop from the ShipData.
Like-for-like baseline: only partners whose destination is >= 0.9 contact away (a standing partner's destination is
its position); the rest were stacked by their orders and avoidance leaves them alone (plan rule 5).
"""
import collections
import csv
import json
import math
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
SHIP_DATA = ROOT / "Assets" / "Settings" / "Data" / "Ship"
MAX_GAP = 6.5
CONTACT = 0.9
DEEP = 0.5
TIER_NAMES = ["Deep", "Lowest", "Low", "LowMid", "Mid", "HighMid", "High", "Highest"]
TIER_FIELDS = ["deep", "lowest", "low", "lowMid", "mid", "highMid", "high", "highest"]
GAP_BUCKETS = ((0.9, "< 0.9"), (1.5, "0.9-1.5"), (3.0, "1.5-3"), (math.inf, "> 3"))


def _field(text, name):
    match = re.search(r"^\s*(?:<%s>k__BackingField|%s):\s*(.+)$" % (name, name), text, re.MULTILINE)
    return match.group(1).strip() if match else None


def load_ships(ship_data=SHIP_DATA):
    """shipType -> (tier index, tier height, hull bottom, hull top, navigation radius)."""
    tier_assets = {}
    for meta in ship_data.rglob("*HeightTiersData.asset.meta"):
        guid = _field(meta.read_text(encoding="utf-8"), "guid")
        text = meta.with_suffix("").read_text(encoding="utf-8")
        offset = float(_field(text, "offset"))
        tier_assets[guid] = [offset + float(_field(text, name)) for name in TIER_FIELDS]
    ships = {}
    for asset in ship_data.rglob("*ShipData.asset"):
        text = asset.read_text(encoding="utf-8")
        tier = _field(text, "HeightTier")
        radius = _field(text, "NavigationRadius")
        reference = re.search(r"heightTiers: \{fileID: \d+, guid: (\w+)", text)
        if tier is None or radius is None or reference is None or reference.group(1) not in tier_assets:
            continue
        tier = int(tier)
        ships[asset.stem.replace("ShipData", "")] = (
            tier, tier_assets[reference.group(1)][tier], float(_field(text, "HullBottom")),
            float(_field(text, "HullTop")), float(radius))
    return ships


def _number(row, name, default=0.0):
    value = row.get(name)
    return float(value) if value not in (None, "") else default


def ship_seconds(rows, ships):
    """second -> entity -> sample dict, interpolated between consecutive rows of each ship."""
    per = collections.defaultdict(list)
    for row in rows:
        ship = ships.get(row["shipType"])
        if ship is None:
            continue
        height = _number(row, "y", ship[1]) if row.get("y") not in (None, "") else ship[1]
        per[row["entityId"]].append((float(row["timeScaledSinceStartup"]), float(row["x"]), float(row["z"]), height,
                                     row["moving"] == "1", row["shipType"], _number(row, "destinationX"),
                                     _number(row, "destinationZ")))
    grid = collections.defaultdict(dict)
    for entity, samples in per.items():
        samples.sort()
        for a, b in zip(samples, samples[1:]):
            gap = b[0] - a[0]
            if gap <= 0 or gap > MAX_GAP:
                continue
            for second in range(math.ceil(a[0]), math.floor(b[0]) + 1):
                f = (second - a[0]) / gap
                ship = ships[a[5]]
                grid[second][entity] = {
                    "x": a[1] + (b[1] - a[1]) * f, "z": a[2] + (b[2] - a[2]) * f,
                    "bottom": a[3] + (b[3] - a[3]) * f + ship[2], "top": a[3] + (b[3] - a[3]) * f + ship[3],
                    "radius": ship[4], "tier": ship[0], "flying": a[4], "type": a[5],
                    "destination": (a[6], a[7]) if a[4] else None}
    return grid


def _destination(sample):
    return sample["destination"] if sample["flying"] else (sample["x"], sample["z"])


def analyse(rows, ships):
    grid = ship_seconds(rows, ships)
    counts = collections.Counter()
    tiers = collections.Counter()
    gaps = collections.Counter()
    for samples in grid.values():
        items = list(samples.items())
        flags = collections.defaultdict(set)
        for i, (first_id, a) in enumerate(items):
            for second_id, b in items[i + 1:]:
                if not (a["bottom"] < b["top"] and b["bottom"] < a["top"]):
                    continue
                contact = a["radius"] + b["radius"]
                distance = math.hypot(a["x"] - b["x"], a["z"] - b["z"])
                if distance >= CONTACT * contact:
                    continue
                da, db = _destination(a), _destination(b)
                destination_gap = math.hypot(da[0] - db[0], da[1] - db[1]) / contact
                apart = destination_gap >= CONTACT
                if a["flying"] and b["flying"]:
                    gaps[next(label for limit, label in GAP_BUCKETS if destination_gap < limit)] += 1
                for me, other in ((first_id, b), (second_id, a)):
                    flags[me].add("any")
                    flags[me].add("vsFlying" if other["flying"] else "vsStanding")
                    if distance < DEEP * contact:
                        flags[me].add("deep")
                    if apart:
                        flags[me].add("apart")
                        if distance < DEEP * contact:
                            flags[me].add("apartDeep")
        for entity, sample in items:
            kind = "flying" if sample["flying"] else "standing"
            counts[kind] += 1
            tiers[TIER_NAMES[sample["tier"]]] += 1
            for flag in flags.get(entity, ()):
                counts[kind + ":" + flag] += 1
    return counts, tiers, gaps


def share(part, whole):
    return round(100.0 * part / whole, 1) if whole else None


def summary(counts, tiers, gaps):
    flying, standing = counts["flying"], counts["standing"]
    gap_total = sum(gaps.values())
    return {
        "shipSeconds": flying + standing,
        "flyingShare": share(flying, flying + standing),
        "standingOverlapped": share(counts["standing:any"], standing),
        "flyingOverlapped": share(counts["flying:any"], flying),
        "flyingDeep": share(counts["flying:deep"], flying),
        "flyingVsFlying": share(counts["flying:vsFlying"], flying),
        "flyingVsStanding": share(counts["flying:vsStanding"], flying),
        "allOverlapped": share(counts["flying:any"] + counts["standing:any"], flying + standing),
        "flyingOverlappedDestinationsApart": share(counts["flying:apart"], flying),
        "flyingDeepDestinationsApart": share(counts["flying:apartDeep"], flying),
        "flyingPairDestinationGaps": {label: share(gaps[label], gap_total) for _, label in GAP_BUCKETS},
        "flyingPairSeconds": gap_total,
        "samplesPerTier": {name: tiers[name] for name in TIER_NAMES if tiers[name]},
    }


def main(arguments):
    as_json = "--json" in arguments
    paths = [argument for argument in arguments if argument != "--json"]
    if not paths:
        print(__doc__)
        return 2
    ships = load_ships()
    results = {}
    for path in paths:
        with open(path, encoding="utf-8", errors="ignore") as stream:
            results[pathlib.Path(path).name] = summary(*analyse(csv.DictReader(stream), ships))
    if as_json:
        print(json.dumps(results, indent=2))
        return 0
    for name, result in results.items():
        print(name)
        for key, value in result.items():
            print(f"  {key}: {value}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
