"""Summary of one loading audit run set, or the difference between two.

usage: python Tools/LoadingAudit/compare.py <run_folder>
       python Tools/LoadingAudit/compare.py <base_run_folder> <candidate_run_folder>

A run folder holds <scenario>_first/ and <scenario>_<nn>/ with a transitions.csv each. Rows with completed=false and
cells that are empty or "unavailable" are skipped. The first battle of a session and the later ones are separate groups.
"""
import csv
import statistics
import sys
from pathlib import Path

CSV_FILE = "transitions.csv"
FIRST_RUN = "first"
MISSING = {"", "unavailable"}
# longest_frames is a list ("end:length|..."), read by eye in the CSV.
IDENTITY = {"run_id", "cycle", "transition", "completed", "longest_frames"}


def group_of(scenario, row):
    cycle = int(row["cycle"])
    if cycle == 0:
        return f"{scenario} | {row['transition']}"
    return f"{scenario} | {row['transition']} | battle {'1' if cycle == 1 else '2+'}"


def read(run_folder):
    """Returns (warm, first): group -> metric -> values, in file order."""
    files = sorted(Path(run_folder).glob(f"*/{CSV_FILE}"))
    if not files:
        sys.exit(f"No */{CSV_FILE} in {run_folder}")
    warm, first = {}, {}
    for file in files:
        scenario, _, label = file.parent.name.rpartition("_")
        target = first if label == FIRST_RUN else warm
        with open(file, encoding="utf-8", newline="") as stream:
            for row in csv.DictReader(stream):
                if row["completed"] != "true":
                    print(f"skipped, not completed: {file.parent.name} cycle {row['cycle']} {row['transition']}")
                    continue
                metrics = target.setdefault(group_of(scenario, row), {})
                for metric, cell in row.items():
                    if metric not in IDENTITY:
                        values = metrics.setdefault(metric, [])
                        if cell not in MISSING:
                            values.append(float(cell))
    return warm, first


def number(value):
    return f"{value:,.0f}" if abs(value) >= 100000 else f"{value:,.1f}"


def table(header, rows):
    widths = [max(len(row[i]) for row in [header] + rows) for i in range(len(header))]
    for row in [header] + rows:
        print("  " + "  ".join(cell.ljust(widths[i]) if i == 0 else cell.rjust(widths[i]) for i, cell in enumerate(row)))


def summarize(title, groups):
    print(f"\n=== {title} ===")
    for group, metrics in groups.items():
        print(f"\n{group}")
        table(["metric", "n", "median", "min", "max"],
              [[metric, str(len(values)), number(statistics.median(values)), number(min(values)), number(max(values))]
               for metric, values in metrics.items() if values])
        print_missing(metrics)


def compare(base, candidate):
    for group, base_metrics in base.items():
        if group not in candidate:
            print(f"\n{group}\n  not in the candidate")
            continue
        rows = []
        for metric, base_values in base_metrics.items():
            values = candidate[group].get(metric, [])
            if not base_values or not values:
                continue
            before, after = statistics.median(base_values), statistics.median(values)
            delta = after - before
            percent = f"{delta / before * 100:+.1f}%" if before else "-"
            spread = max(base_values) - min(base_values)
            verdict = "one base value" if len(base_values) < 2 else "yes" if abs(delta) > spread else "no"
            rows.append([metric, number(before), number(after), number(delta), percent, verdict])
        print(f"\n{group}")
        table(["metric", "base", "candidate", "delta", "delta %", "beyond base range"], rows)
        print_missing(base_metrics)
    for group in candidate:
        if group not in base:
            print(f"\n{group}\n  not in the base")


def print_missing(metrics):
    missing = [metric for metric, values in metrics.items() if not values]
    if missing:
        print("  no value: " + ", ".join(missing))


def main(arguments):
    if len(arguments) == 1:
        warm, first = read(arguments[0])
        summarize("warm runs", warm)
        if first:
            summarize("first run after the build (not in the numbers above)", first)
    elif len(arguments) == 2:
        compare(read(arguments[0])[0], read(arguments[1])[0])
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main(sys.argv[1:])
