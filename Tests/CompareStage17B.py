"""Summarize paired marketing trials. Pass a TestResults run name."""
import csv
import sys
from collections import Counter, defaultdict
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "TestResults"
run = (root / sys.argv[1]).resolve()
assert run.parent == root and run.name.startswith("17B-")
extended = (run / "2-0-1-altb.csv").exists()
modes = "ABbCcNDrdLEeFGJKTUHVWXIYZM" if extended else "ABCDEFGHI"
groups = defaultdict(list)
for seats in range(2, 6):
    for wait in range(2):
        for seed in (1, 42, 99):
            natural = []
            for mode in modes:
                totals = Counter()
                label = "alt" + mode if mode.islower() else mode
                day = 0
                with (run / f"{seats}-{wait}-{seed}-{label}.csv").open() as stream:
                    for day, row in enumerate(csv.DictReader(stream), 1):
                        assert int(row["day"]) == day and row["strategy"] == mode
                        assert (int(row["seats"]), int(row["wait"]), int(row["seed"])) == (seats, wait, seed)
                        if mode == "A":
                            natural.append(row["kind"])
                        assert row["kind"] == natural[day-1]
                        totals.update({k: int(v) for k, v in row.items()
                                       if k not in ("kind", "strategy", "levels", "maxLoad")})
                        totals["levels"] = int(row["levels"])
                        totals["maxLoad"] = int(row["maxLoad"])
                        if extended:
                            assert totals["profit"] + 2500 == int(row["balance"]) >= 0
                            totals["paid"] += int(row["fee"]) > 0
                            totals["capped"] = int(row["capped"])
                            if totals["capped"] and not totals["firstCap"]:
                                totals["firstCap"] = day
                            if 101 <= day <= 160:
                                for k in ("served", "requests", "profit"):
                                    totals["leave_"+k] += int(row[k])
                        if day in (30, 365, 1000):
                            for size in (0, seats):
                                groups[day, size, mode].append(totals.copy())
                    assert day == 1000

with (run / "summary.csv").open("w", newline="") as output:
    writer = csv.writer(output)
    fields = "extra fee profit done full timeout closing requests served fatigue levels maxLoad regularExtra newExtra away".split()
    if extended:
        fields.extend("paid blocked rest trim uniqueNew capped leave_served leave_requests leave_profit".split())
        writer.writerow(["days", "seats", "mode", "wins", "profitDelta", "capTrials", "earliestCap", *fields])
    else:
        writer.writerow(["days", "seats", "mode", "wins", "profitDelta", *fields])
    for (day, size, mode), trials in sorted(groups.items()):
        base = groups[day, size, "A"]
        delta = [t["profit"] - b["profit"] for t, b in zip(trials, base)]
        n = len(trials)
        assert n == (6 if size else 24)
        caps = [t["firstCap"] for t in trials if t["firstCap"]]
        writer.writerow([day, size, mode, sum(d > 0 for d in delta), round(sum(delta)/n, 2),
                         *([len(caps), min(caps, default=0)] if extended else []),
                         *(round(sum(t[k] for t in trials)/n, 2) for k in fields)])
