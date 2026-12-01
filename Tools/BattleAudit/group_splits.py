"""Count pace groups that split around obstacles (group navigation step 4a-2 evidence).

Reads a BattleTelemetry *_ai_orders.csv. Uses `plan` rows that carry `group=<order>.<cluster>` and
`detour=(x,z)` (the first path corner around an obstacle). A ship's detour side is the sign of the
corner relative to its straight line from origin to destination. A group splits when, within one
order, ships detour around the same obstacle (corners closer than --corner-distance) on opposite sides.
Only each ship's first detoured plan per group counts: later replans follow the fight, not the group.

    python Tools/BattleAudit/group_splits.py <ai_orders.csv> [--corner-distance 1500]
"""
import argparse
import collections
import csv
import math
import re

KIND, PLAYER, ENTITY, X, Z, REASON, SHIP_TYPE = 2, 3, 4, 10, 11, 26, 29
PLAN = re.compile(r"dest=\((-?\d+),(-?\d+)\).*detour=\((-?\d+),(-?\d+)\).*group=(\S+)")
GROUP = re.compile(r"group=(\S+)")


def first_detours(rows):
    """{group: [(entity, player, shipType, side, corner)]}, first detoured plan per ship and group."""
    groups = collections.defaultdict(list)
    seen = set()
    for row in rows:
        if len(row) <= SHIP_TYPE or row[KIND] != "plan":
            continue
        match = PLAN.search(row[REASON])
        if not match or (match.group(5), row[ENTITY]) in seen:
            continue
        seen.add((match.group(5), row[ENTITY]))
        origin = (float(row[X]), float(row[Z]))
        dest = (float(match.group(1)), float(match.group(2)))
        corner = (float(match.group(3)), float(match.group(4)))
        cross = (dest[0] - origin[0]) * (corner[1] - origin[1]) - (dest[1] - origin[1]) * (corner[0] - origin[0])
        groups[match.group(5)].append((row[ENTITY], row[PLAYER], row[SHIP_TYPE], 1 if cross > 0 else -1, corner))
    return groups


def split_pairs(members, corner_distance):
    """Member pairs that pass the same obstacle (near corners) on opposite sides."""
    pairs = []
    for i, first in enumerate(members):
        for second in members[i + 1:]:
            if first[3] != second[3] and math.dist(first[4], second[4]) < corner_distance:
                pairs.append((first, second))
    return pairs


def report(path, corner_distance):
    with open(path, encoding="utf-8") as stream:
        rows = list(csv.reader(stream))[1:]
    grouped_ships = collections.defaultdict(set)
    for row in rows:
        if len(row) > REASON and row[KIND] == "plan":
            match = GROUP.search(row[REASON])
            if match:
                grouped_ships[match.group(1)].add(row[ENTITY])
    groups = first_detours(rows)
    lines = [f"groups with >=2 planned ships: {sum(1 for s in grouped_ships.values() if len(s) >= 2)}",
             f"groups where >=2 ships detoured: {sum(1 for m in groups.values() if len(m) >= 2)}"]
    split = {group: split_pairs(members, corner_distance) for group, members in groups.items()}
    split = {group: pairs for group, pairs in split.items() if pairs}
    by_player = collections.Counter(pairs[0][0][1] for pairs in split.values())
    lines.append(f"split groups (same obstacle, opposite sides): {len(split)} by player {dict(by_player)}")
    for group, pairs in sorted(split.items(), key=lambda item: -len(item[1]))[:10]:
        first, second = pairs[0]
        lines.append(f"  group {group}: {len(pairs)} pairs, e.g. {first[2]}#{first[0]} side {first[3]:+d} "
                     f"vs {second[2]}#{second[0]} side {second[3]:+d}, corners {first[4]} {second[4]}")
    return "\n".join(lines)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("orders_csv")
    parser.add_argument("--corner-distance", type=float, default=1500.0)
    arguments = parser.parse_args()
    print(report(arguments.orders_csv, arguments.corner_distance))
