"""Prints fixed line-up slots for one group, to paste into scenarios.json.

Usage: python lineup.py <centerX> <centerZ> <facingX> <facingZ> "<front row types>|<back row types>" [gapInHullLengths]
Example: python lineup.py -2500 -3700 -1000 -2000 "ISDI,ISDII,Tector,Gladiator|VictoryI,ArquitensImperialCruiser,RaiderCorvette,Tartan"
Dreadnoughts: pass a gap of 0.5; 1.5 lengths of a Malevolence is 763 units between two hulls.

Rows face (facingX, facingZ); the first row is the front row. Free space between two hulls is at least
1.5 x the longer hull's length (2 * HullHalfLength) side by side and front to back:
  side pitch = halfWidthA + halfWidthB + 1.5 * max(lengthA, lengthB)
  row pitch  = max halfLength of row k + max halfLength of row k+1 + 1.5 * longest hull of both rows
gapInHullLengths replaces the 1.5.
Each slot also gets an approach point APPROACH_DISTANCE behind it, so the ship ends its single-ship
waypoint move facing the row direction.
"""
import json
import math
import sys

APPROACH_DISTANCE = 150.0
GAP_IN_HULL_LENGTHS = 1.5

# HullHalfLength, HullHalfWidth (ShipData; same values as <stem>_avoidance_ships.csv).
HULLS = {
    "ISDI": (84.0, 47.13), "ISDII": (84.0, 47.13), "Tector": (84.0, 47.13), "Gladiator": (45.0, 28.95),
    "VictoryI": (47.59, 29.22), "VictoryII": (47.25, 28.11), "ArquitensImperialCruiser": (17.06, 12.62),
    "RaiderCorvette": (7.87, 3.16), "Tartan": (13.12, 4.54),
    "Lucrehulk": (167.09, 144.47), "Malevolence": (254.36, 70.93), "Invincible": (105.58, 19.67),
    "RecusantDreadnought": (88.55, 14.82), "Providence": (62.0, 10.64), "Munificent": (46.41, 21.87),
    "AssaultFrigateMkII": (36.75, 25.58), "BothanAssaultCruiser": (44.62, 13.27), "CD273": (26.48, 4.83),
    "CorellianBattlecruiser": (42.0, 13.07), "CorellianCorvette": (7.9, 3.34), "Dauntless": (66.67, 13.62),
    "Endurance": (54.6, 28.35), "HomeOne": (199.49, 43.39), "Liberator": (31.5, 20.11), "MC30c": (31.51, 4.63),
    "MC50": (34.33, 12.94), "MC75Profundity": (63.28, 14.5), "MC80Freedom": (63.58, 17.52),
    "MC80Independence": (199.55, 48.81), "MC80Justice": (63.0, 18.63), "MC80bRemonda": (63.0, 26.48),
    "MediatorBattlecruiser": (116.08, 30.32), "MonCalCruiser": (63.0, 34.07), "Nebula": (54.6, 28.35),
    "NebulonB": (31.5, 6.4), "ViscountDreadnought": (893.22, 252.31), "ViscountPrototype": (157.5, 47.96),
}


def row_sides(types, gap_lengths):
    sides = [0.0]
    for a, b in zip(types, types[1:]):
        gap = gap_lengths * 2.0 * max(HULLS[a][0], HULLS[b][0])
        sides.append(sides[-1] + HULLS[a][1] + HULLS[b][1] + gap)
    mid = sides[-1] / 2.0
    return [s - mid for s in sides]


def slots(cx, cz, fx, fz, rows, gap_lengths=GAP_IN_HULL_LENGTHS):
    hx, hz = fx - cx, fz - cz
    n = math.hypot(hx, hz)
    hx, hz = hx / n, hz / n
    rx, rz = hz, -hx
    alongs = [0.0]
    for a, b in zip(rows, rows[1:]):
        longest = max(HULLS[t][0] for t in a + b)
        pitch = max(HULLS[t][0] for t in a) + max(HULLS[t][0] for t in b) + gap_lengths * 2.0 * longest
        alongs.append(alongs[-1] - pitch)
    mid = alongs[-1] / 2.0
    out = []
    for row, along in zip(rows, alongs):
        for t, side in zip(row, row_sides(row, gap_lengths)):
            x = cx + hx * (along - mid) + rx * side
            z = cz + hz * (along - mid) + rz * side
            out.append({"type": t, "slot": [round(x, 1), round(z, 1)],
                        "approach": [round(x - hx * APPROACH_DISTANCE, 1), round(z - hz * APPROACH_DISTANCE, 1)]})
    return out


if __name__ == "__main__":
    a = sys.argv[1:]
    rows = [r.split(",") for r in a[4].split("|")]
    gap = float(a[5]) if len(a) > 5 else GAP_IN_HULL_LENGTHS
    print(json.dumps(slots(float(a[0]), float(a[1]), float(a[2]), float(a[3]), rows, gap)))
