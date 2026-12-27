"""Check the 365-day Debug run, pairing each strategy to its own no-ad control."""
import csv
import sys
from collections import defaultdict, Counter
from itertools import product
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "TestResults"
run = (root / sys.argv[1]).resolve()
assert run.parent == root and run.name.startswith("17C-")
options = ("A0 V0 T300 U300 B200 B300 B400 N200 N300 N450 r150 r250 r350 "
           "E400 E600 E800 B300v N300v r250v E600v U300v T300v E600w").split()
overlap = "--overlap" in sys.argv
if overlap:
    options = ["A0", "V0", "N300", "N300v"]
arrival = dict(Normal=8, Quiet=5, Early=7, Late=7, Busy=10)
metrics = "profit extra fee done full timeout closing served requests fatigue blocked trim uniqueNew".split()
groups = defaultdict(list)
for seats, wait, seed in product(range(2, 6), range(2), (1, 42, 99)):
    natural = []
    for level in (20, 60, 90):
        baseline = {}
        for option in options:
            totals = Counter()
            with (run / f"{seats}-{wait}-{seed}-{level}-{option}.csv").open() as f:
                day = 0
                for day, row in enumerate(csv.DictReader(f), 1):
                    assert row["strategy"] == option[0]
                    assert tuple(int(row[k]) for k in ("seats", "wait", "seed", "day")) == (seats, wait, seed, day)
                    if day == 1:
                        assert int(row["levels"]) == level * 12
                    if level == 20 and option == "A0":
                        natural.append(row["kind"])
                    assert row["kind"] == natural[day-1]
                    stats = {k: int(row[k]) for k in metrics}
                    assert sum(stats[k] for k in ("done", "full", "timeout", "closing")) == arrival[row["kind"]] + stats["extra"]
                    assert 0 <= stats["extra"] <= (7 if option == "E600w" else 5)
                    assert (stats["extra"] == 0) == (stats["fee"] == 0)
                    totals.update(stats)
                    if option.endswith(("v", "w")):
                        totals["both"] += stats["fee"] == 300 + int(option[1:-1])
                    totals["paid"] += stats["fee"] > 0
                    assert 2500 + totals["profit"] == int(row["balance"]) >= 0
                    if day in (30, 365):
                        if option == "A0":
                            baseline[day] = totals.copy()
                        out = totals.copy()
                        out["gain"] = totals["profit"] - baseline[day]["profit"]
                        out["doneDelta"] = totals["done"] - baseline[day]["done"]
                        out["wins"] = int(out["gain"] > 0)
                        for size, start in product((0, seats), (0, level)):
                            groups[day, option, size, start].append(out)
                assert day == (30 if overlap else 365)

with (run / "summary.csv").open("w", newline="") as f:
    writer = csv.writer(f)
    fields = ["gain", "doneDelta", "paid", "both", *metrics]
    writer.writerow(["days", "option", "seats", "initial", "pairs", "wins", *fields])
    for key, trials in sorted(groups.items()):
        n = len(trials)
        assert n == (6 if key[2] else 24) * (1 if key[3] else 3)
        writer.writerow([*key, n, sum(t["wins"] for t in trials),
                         *(round(sum(t[k] for t in trials)/n, 2) for k in fields)])
print(len(groups), "groups verified")
