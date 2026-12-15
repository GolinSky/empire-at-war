"""Hull-contact pair-seconds per scenario step, from a run_battle.sh manifest and the battle's telemetry (read only).

Usage: python contact_seconds.py <outDir>[,<outDir>...]

Per step: contact rows of <stem>_avoidance_contacts.csv whose orderTime lies in [startTime, endTime] and where at
least one ship of the pair was ordered in the step. Each row weighs the real spacing from its tick to the next tick
in <stem>_avoidance.csv, capped at 0.5 s. A manifest without steps (spectator) gets whole-battle totals instead.
"""
import collections
import csv
import json
import os
import pathlib
import sys

TELEMETRY = pathlib.Path(os.environ["USERPROFILE"]) / "AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry"
MAX_TICK_SECONDS = 0.5


def rows(stem, suffix):
    with open(TELEMETRY / f"{stem}_{suffix}.csv", encoding="utf-8", errors="ignore") as f:
        return list(csv.DictReader(f))


def tick_seconds(ticks):
    times = [float(r["time"]) for r in ticks]
    out = {}
    for i, t in enumerate(times):
        gap = times[i + 1] - t if i + 1 < len(times) else 0.0
        out[round(t, 2)] = min(gap, MAX_TICK_SECONDS)
    return out


def step_table(manifest, contacts, dt):
    types = {i: t for g in manifest["groups"] for i, t in zip(g["entityIds"], g["types"])}
    name = lambda e: f"{types.get(e, '?')}({e})"
    result = {}
    for step in manifest["steps"]:
        ordered = {i for o in step["orders"] for i in o["entityIds"]}
        pairs = collections.Counter()
        for r in contacts:
            a, b = int(r["entityA"]), int(r["entityB"])
            if step["startTime"] <= float(r["orderTime"]) <= step["endTime"] and (a in ordered or b in ordered):
                pairs[(a, b)] += dt.get(round(float(r["time"]), 2), 0.0)
        worst = pairs.most_common(1)
        result[step["name"]] = {
            "pairSeconds": round(sum(pairs.values()), 2),
            "worstPair": f"{name(worst[0][0][0])}/{name(worst[0][0][1])} {worst[0][1]:.1f}s" if worst else "",
        }
    return result


def battle_totals(ticks, contacts, dt):
    flat_ok = all(int(r["flatContacts"]) >= int(r["contacts"]) for r in ticks)
    return {
        "contactPairSeconds": round(sum(dt.get(round(float(r["time"]), 2), 0.0) for r in contacts), 1),
        "shipSeconds": round(sum((int(r["planning"]) + int(r["notPlanning"])) * dt[round(float(r["time"]), 2)] for r in ticks), 1),
        "contactsSum": sum(int(r["contacts"]) for r in ticks),
        "flatContactsSum": sum(int(r["flatContacts"]) for r in ticks),
        "flatContactsAtLeastContactsEveryTick": flat_ok,
        "ticks": len(ticks),
        "sampleContactHeights": [{k: r[k] for k in ("orderTime", "entityA", "entityB", "yA", "yB")} for r in contacts[:: max(1, len(contacts) // 3)][:3]],
    }


def main():
    for out_dir in sys.argv[1].split(","):
        manifest = json.loads(pathlib.Path(out_dir, "manifest.json").read_text(encoding="utf-8"))
        stem = manifest["telemetryStem"]
        ticks = rows(stem, "avoidance")
        contacts = rows(stem, "avoidance_contacts")
        dt = tick_seconds(ticks)
        report = {"outDir": out_dir, "stem": stem, "mapSeed": manifest["mapSeed"], "battle": battle_totals(ticks, contacts, dt)}
        if manifest["steps"]:
            table = step_table(manifest, contacts, dt)
            report["steps"] = table
            report["totalS1toS9"] = round(sum(v["pairSeconds"] for k, v in table.items() if k.startswith("S")), 1)
        print(json.dumps(report, indent=1))


main()
