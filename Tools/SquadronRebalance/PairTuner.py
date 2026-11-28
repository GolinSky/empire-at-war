"""Read-only all-pairs squadron tuner on top of DuelSim. Requires PyYAML.

Run: python Tools/SquadronRebalance/PairTuner.py [--config PairTunerConfig.json] [--trials N] [--sweeps N]
                                                 [--out result.json] [--evaluate-only]

Reads live WeaponsData, DamageMatrixData and Squadron/*SquadronData, then applies the config's
price, laser bolt (damage per hit vs a fighter, after the damage matrix), hull and shields.
Never writes assets.

Goal: every pair inside a group trades evenly at equal credits. Each pair fights all at once with
exact credit counts (counts = price ratio, e.g. 7 X-Wings vs 10 TIE Fighters). Score = share of the
left side's hull + shields left minus the right side's (-1..1, 0 = even). Coordinate descent scales
one unit's hull (shield share kept) and laser bolt (inside its boltRange) to minimise the sum of its
squared pair scores plus THIN_PENALTY per thin breakpoint it takes part in; the group anchor stays fixed. Each candidate hull is moved to the nearest value with no thin laser breakpoint against
any configured shooter (DuelSim rule: hull left before the kill >= 5% at base, x1.1 hull and x1.1
damage, and overkill >= 2%, when the kill takes 6 hits or fewer).
Same model limits as DuelSim: no torpedoes/ion vs craft, arcs, speed, regeneration, abilities.
"""
import argparse
import heapq
import json
import math
import random
import sys
from multiprocessing import Pool
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import DuelSim as ds  # noqa: E402

CONFIG = Path(__file__).resolve().with_name("PairTunerConfig.json")
LASERS = (13, 14)
MAX_COUNT = 14
SNAP_RANGE = 0.08
# Loss added per thin breakpoint the tuned unit takes part in (as shooter or target).
THIN_PENALTY = 0.01

_units = {}
_matrix = None
_config = None


def Setup(config):
    global _matrix, _config
    _config = config
    weapons, _matrix = ds.Read(ds.WEAPONS), ds.LoadMatrix()
    for group in config["groups"].values():
        for name, entry in group["units"].items():
            unit = ds.Unit(name, weapons, _matrix)
            unit.price = entry["price"]
            unit.shieldShare = entry["shields"] / entry["hull"]
            unit.boltRange = entry["boltRange"]
            unit.baseGuns = list(unit.guns)
            raw, damageType = unit.Laser()[:2]
            unit.rawLaserVsFighter = raw * _matrix[damageType]["damage"]["fighter"]
            SetBolt(unit, entry["laserBolt"])
            SetHull(unit, entry["hull"])
            _units[name] = unit


def SetHull(unit, hull):
    unit.hull = hull
    unit.shields = round(hull * unit.shieldShare)


def SetBolt(unit, bolt):
    """Scales the unit's lasers so one hit deals `bolt` to a fighter; other anti-craft guns stay."""
    unit.bolt = bolt
    scale = bolt / unit.rawLaserVsFighter
    unit.guns = [(b * scale if k in LASERS else b, k, c, s) for b, k, c, s in unit.baseGuns]


def State():
    return {name: (unit.hull, unit.bolt) for name, unit in _units.items()}


def ApplyState(state):
    for name, (hull, bolt) in state.items():
        SetBolt(_units[name], bolt)
        SetHull(_units[name], hull)


def Counts(a, b):
    divisor = math.gcd(a.price, b.price)
    na, nb = b.price // divisor, a.price // divisor
    while max(na, nb) > MAX_COUNT and na % 2 == 0 and nb % 2 == 0:
        na, nb = na // 2, nb // 2
    return na, nb


def Fight(a, na, b, nb, rng):
    """All squadrons of both sides fight at once; returns the share of hull + shields each side keeps."""
    sides = []
    for unit, count in ((a, na), (b, nb)):
        crafts = [[unit.hull, unit.shields] for _ in range(unit.count * count)]
        sides.append((unit, crafts, list(range(len(crafts))), (unit.hull + unit.shields) * len(crafts)))
    events = []
    for side, (unit, crafts, _, _) in enumerate(sides):
        for index in range(len(crafts)):
            for gun in unit.guns:
                heapq.heappush(events, (rng.random() * gun[2], rng.random(), side, index, gun))
    while events:
        time, _, side, index, gun = heapq.heappop(events)
        crafts = sides[side][1]
        if crafts[index][0] <= 0:
            continue
        enemy, enemyCrafts, enemyAlive, _ = sides[1 - side]
        if not enemyAlive:
            break
        bolt, damageType, cycle, shots = gun
        target = rng.choice(enemyAlive)
        craft = enemyCrafts[target]
        accuracy = _matrix[damageType]["accuracy"][enemy.shipClass]
        for _ in range(shots):
            if craft[0] > 0 and rng.random() < accuracy:
                ds.Hit(_matrix, enemy, craft, bolt, damageType)
        if craft[0] <= 0:
            enemyAlive.remove(target)
        heapq.heappush(events, (time + cycle, rng.random(), side, index, gun))
    left = [sum(max(0, c[0]) + max(0, c[1]) for c in crafts if c[0] > 0) / total
            for _, crafts, _, total in sides]
    return left[0], left[1]


def Score(a, b, trials, seed):
    na, nb = Counts(a, b)
    total = wins = 0.0
    for trial in range(trials):
        # Same seeds for every candidate: common random numbers make candidates comparable.
        left, right = Fight(a, na, b, nb, random.Random(seed * 100003 + trial))
        total += left - right
        wins += left > 0
    return total / trials, wins / trials


def IsThin(attacker, target):
    results = [ds.Breakpoint(_matrix, attacker, target),
               ds.Breakpoint(_matrix, attacker, target, hullScale=1.1),
               ds.Breakpoint(_matrix, attacker, target, damageScale=1.1)]
    worst = min(before for _, before, _ in results)
    return (worst < ds.MIN_MARGIN and min(h for h, _, _ in results) <= ds.MAX_BREAKPOINT_HITS
            or results[0][2] < ds.MIN_OVERKILL and results[0][0] <= ds.MAX_BREAKPOINT_HITS)


def ThinCount(target):
    return sum(IsThin(attacker, target) for attacker in _units.values())


def ThinAsAttacker(attacker):
    return sum(IsThin(attacker, target) for target in _units.values())


def Snap(unit, hull):
    """Nearest hull within the snap range with the fewest thin breakpoints."""
    best = None
    for candidate in range(max(1, round(hull * (1 - SNAP_RANGE))), round(hull * (1 + SNAP_RANGE)) + 1):
        SetHull(unit, candidate)
        key = (ThinCount(unit), abs(candidate - hull))
        if best is None or key < best[0]:
            best = (key, candidate)
    return best[1]


def Pairs(group):
    names = list(_config["groups"][group]["units"])
    return [(a, b) for i, a in enumerate(names) for b in names[i + 1:]]


def SeedOf(a, b):
    return sum(ord(c) for c in a + "|" + b)


def EvaluateCandidate(task):
    """Worker: loss of one unit at one hull and bolt, against every other unit of its group,
    plus a penalty per thin breakpoint the unit takes part in."""
    group, name, hull, bolt, state, trials = task
    ApplyState(state)
    unit = _units[name]
    SetBolt(unit, bolt)
    SetHull(unit, hull)
    loss = THIN_PENALTY * (ThinCount(unit) + ThinAsAttacker(unit))
    for a, b in Pairs(group):
        if name in (a, b):
            score, _ = Score(_units[a], _units[b], trials, SeedOf(a, b))
            loss += score * score
    return name, hull, bolt, loss


def EvaluatePair(task):
    a, b, state, trials = task
    ApplyState(state)
    score, win = Score(_units[a], _units[b], trials, SeedOf(a, b) + 7)
    return a, b, score, win


def Report(pool, trials):
    state = State()
    for group, data in _config["groups"].items():
        names = list(data["units"])
        results = pool.map(EvaluatePair, [(a, b, state, trials) for a, b in Pairs(group)])
        table = {(a, b): (s, w) for a, b, s, w in results}
        table.update({(b, a): (-s, 1 - w) for a, b, s, w in results})
        print(f"\n{group}: equal-credit group fights, win share of row (score = row left - column left)")
        print(" " * 16 + "".join(f"{n[:11]:>14}" for n in names))
        for a in names:
            cells = ["             -" if a == b else f"{table[(a, b)][1]:>6.0%} ({table[(a, b)][0]:+.2f})"
                     for b in names]
            print(f"{a:>15} " + "".join(cells))
        print("  worst |score|: " + ", ".join(f"{a}-{b} {s:+.2f}" for a, b, s, _ in
                                              sorted(results, key=lambda r: -abs(r[2]))[:4]))
    print("\nThin laser breakpoints left: " + (", ".join(
        f"{n} {ThinCount(u)}" for n, u in _units.items() if ThinCount(u)) or "none"))


FAIR_OPPONENT_SQUADRONS = 10


def SideScore(a, na, b, nb, trials, seed):
    total = 0.0
    for trial in range(trials):
        left, right = Fight(a, na, b, nb, random.Random(seed * 100003 + trial))
        total += left - right
    return total / trials


def TieRatio(task):
    """Worker: squadrons of a that tie FAIR_OPPONENT_SQUADRONS of b (interpolated), as value of a / value of b."""
    a, b, trials = task
    ua, ub, nb, seed = _units[a], _units[b], FAIR_OPPONENT_SQUADRONS, SeedOf(a, b)
    lo, hi = 1, 1
    scoreHi = SideScore(ua, hi, ub, nb, trials, seed)
    while scoreHi < 0 and hi < 200:
        lo, hi = hi, hi * 2
        scoreHi = SideScore(ua, hi, ub, nb, trials, seed)
    scoreLo = SideScore(ua, lo, ub, nb, trials, seed)
    while hi - lo > 1:
        mid = (lo + hi) // 2
        score = SideScore(ua, mid, ub, nb, trials, seed)
        if score < 0:
            lo, scoreLo = mid, score
        else:
            hi, scoreHi = mid, score
    tie = hi if scoreHi == scoreLo else lo + (hi - lo) * (-scoreLo) / (scoreHi - scoreLo)
    tie = max(tie, 0.5)
    return a, b, nb / tie


def FairPrices(pool, trials):
    """Least-squares log values from every pair's tie ratio; anchor keeps its price."""
    for group, data in _config["groups"].items():
        names = list(data["units"])
        tasks = [(a, b, trials) for a in names for b in names if a != b]
        ratios = pool.map(TieRatio, tasks)
        # Both directions: log(value_a / value_b) measured from a's and from b's side.
        logs = {}
        for a, b, ratio in ratios:
            logs.setdefault(tuple(sorted((a, b))), []).append(math.log(ratio) if a < b else -math.log(ratio))
        pairs = {k: sum(v) / len(v) for k, v in logs.items()}
        values = {n: 0.0 for n in names}
        for _ in range(500):  # Gauss-Seidel on v_a - v_b = pair log ratio.
            for n in names:
                terms = [values[b] + r if a == n else values[a] - r for (a, b), r in pairs.items() if n in (a, b)]
                values[n] = sum(terms) / len(terms)
        anchor = data["anchor"]
        scale = _units[anchor].price / math.exp(values[anchor])
        fair = {n: math.exp(v) * scale for n, v in values.items()}
        print(f"\n{group}: fair price (anchor {anchor} {_units[anchor].price}); "
              "value ratios from equal-tie squadron counts")
        for n in names:
            residuals = [abs((values[a] - values[b]) - r) for (a, b), r in pairs.items() if n in (a, b)]
            print(f"  {n:>15}: price {_units[n].price:>5} -> fair {fair[n]:6.0f}  "
                  f"(worst pair residual {max(residuals):.0%} of value)")
        print("  pairs (value of first / second): " + ", ".join(
            f"{a}/{b} {math.exp(r):.2f}" for (a, b), r in sorted(pairs.items())))


def Main(arguments):
    config = json.loads(Path(arguments.config).read_text(encoding="utf-8"))
    Setup(config)
    with Pool(initializer=Setup, initargs=(config,)) as pool:
        if arguments.fair_prices:
            FairPrices(pool, arguments.trials)
            return
        if not arguments.evaluate_only:
            hullSteps = [(0.75, 0.87, 1.0, 1.15, 1.33), (0.85, 0.93, 1.0, 1.07, 1.17), (0.93, 0.97, 1.0, 1.03, 1.07)]
            boltSteps = [(0.85, 1.0, 1.15), (0.92, 1.0, 1.08), (0.96, 1.0, 1.04)]
            for sweep in range(arguments.sweeps):
                hullFactors = hullSteps[min(sweep, len(hullSteps) - 1)]
                boltFactors = boltSteps[min(sweep, len(boltSteps) - 1)]
                for group, data in config["groups"].items():
                    for name in data["units"]:
                        if name == data["anchor"]:
                            continue
                        unit = _units[name]
                        startHull, startBolt = unit.hull, unit.bolt
                        candidates = {(startHull, startBolt)}
                        for boltFactor in boltFactors:
                            low, high = unit.boltRange
                            bolt = round(min(high, max(low, startBolt * boltFactor)), 1)
                            SetBolt(unit, bolt)
                            candidates.update((Snap(unit, startHull * f), bolt) for f in hullFactors)
                        SetBolt(unit, startBolt)
                        SetHull(unit, startHull)
                        state = State()
                        results = pool.map(EvaluateCandidate, [(group, name, h, b, state, arguments.trials)
                                                               for h, b in sorted(candidates)])
                        _, hull, bolt, loss = min(results, key=lambda r: r[3])
                        SetBolt(unit, bolt)
                        SetHull(unit, hull)
                        print(f"sweep {sweep + 1} {name:>15}: hull {startHull} -> {hull} shields {unit.shields} "
                              f"bolt {startBolt} -> {bolt} loss {loss:.3f}", flush=True)
        Report(pool, arguments.trials * 2)
    result = {name: {"price": u.price, "hull": u.hull, "shields": u.shields, "laserBolt": u.bolt}
              for name, u in _units.items()}
    print("\nRESULT " + json.dumps(result))
    if arguments.out:
        Path(arguments.out).write_text(json.dumps(result, indent=2), encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--config", default=str(CONFIG))
    parser.add_argument("--trials", type=int, default=40)
    parser.add_argument("--sweeps", type=int, default=3)
    parser.add_argument("--out", default="")
    parser.add_argument("--evaluate-only", action="store_true")
    parser.add_argument("--fair-prices", action="store_true",
                        help="keep stats; print the price each unit should cost from tie counts vs every other unit")
    Main(parser.parse_args())
