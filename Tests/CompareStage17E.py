"""Compare the no-campaign control to stage 17-C and summarize paired operating results."""
import csv
import sys
from collections import Counter, defaultdict
from itertools import product
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "TestResults"


def folder(name, prefix):
    path = (root / name).resolve()
    if path.parent != root or not path.name.startswith(prefix) or not path.is_dir():
        raise ValueError(name)
    return path


run = folder(sys.argv[1], "17E-")
reference = folder(sys.argv[2], "17C-")
totals = defaultdict(Counter)
fields = "day kind extra fee profit done full timeout closing requests served fatigue levels balance".split()
prices = {"None": 0, "Flyer": 300, "Social": 300, "Regulars": 250, "Large": 600}
natural = dict(Quiet=5, Normal=8, Early=7, Late=7, Busy=10)
ads = Counter()
pairs = 0
for seats, wait, seed in product((2, 3, 4, 5), (0, 1), (1, 42, 99)):
    prefix = f"{seats}-{wait}-{seed}-"
    with (reference / (prefix + "20-A0.csv")).open() as f:
        baseline = list(csv.DictReader(f))
    assert len(baseline) == 365
    for mode in "AUTR":
        with (run / (prefix + mode + ".csv")).open() as f:
            rows = list(csv.DictReader(f))
        assert len(rows) == 365
        balance = 2500
        for day, (old, row) in enumerate(zip(baseline, rows), 1):
            assert day == int(row["day"]) and old["kind"] == row["kind"]
            if mode == "A":
                assert all(old[k] == row[k] for k in fields), (prefix, day, old, row)
                pairs += 1
            events = int(row["events"])
            assert not events or (day - 1) % 30 >= 27
            assert int(row["fee"]) == prices[row["ad"]] + (300 if events else 0)
            ads[row["ad"]] += 1
            n = natural[row["kind"]] + int(row["extra"])
            assert n == sum(int(row[k]) for k in ("done", "full", "timeout", "closing"))
            assert row["busy"] == ("Busy" if n >= 10 else row["kind"])
            balance += int(row["profit"])
            assert balance == int(row["balance"])
            for group in (0, seats):
                t = totals[group, mode]
                t.update({k: int(row[k]) for k in "profit fee extra done full timeout closing events".split()})
                t["gain"] += int(row["profit"]) - int(old["profit"])
                t["eventDays"] += events > 0
                t["combinedDays"] += events > 0 and row["ad"] != "None"
                t["busyChanges"] += row["busy"] != row["kind"]
assert len(ads) == 5 and totals[0, "R"]["combinedDays"] > 0
with (run / "summary.csv").open("w", newline="") as f:
    keys = "gain profit fee extra done full timeout closing events eventDays combinedDays busyChanges".split()
    writer = csv.writer(f)
    writer.writerow(["seats", "mode", "runs", "meanGain", *keys])
    for (size, mode), t in sorted(totals.items()):
        n = 6 if size else 24
        writer.writerow([size, mode, n, round(t["gain"]/n, 2), *(t[k] for k in keys)])
print(pairs, "baseline days match across", len(fields), "fields.", dict(ads))
