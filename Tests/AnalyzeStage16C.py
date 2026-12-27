"""Summarize matched 365-day affinity trials."""
import csv
import sys
from collections import defaultdict
from pathlib import Path
from statistics import mean, median

root = Path(__file__).resolve().parents[1] / "TestResults"
folder = (root / sys.argv[1]).resolve()
if folder.parent != root or not folder.name.startswith("16C-"):
    raise ValueError("Expected 16C run directory")

runs = defaultdict(list)
with (folder / "days.csv").open(encoding="utf-8-sig") as f:
    for row in csv.DictReader(f):
        key = tuple(row.pop(k) for k in ("scenario", "mode", "seed", "policy"))
        runs[key].append({k: int(v) for k, v in row.items()})

assert len(runs) == 180
for (case, mode, seed, policy), rows in runs.items():
    assert [r["day"] for r in rows] == list(range(1, 366))
    control = runs[case, "Binary", seed, policy]
    for r, b in zip(rows, control):
        assert r["done"] + r["lost"] == b["done"] + b["lost"]
        assert 0 <= r["served"] <= r["requests"] <= r["done"]
        assert 0 <= r["score"] <= 100 * r["done"]
        if r["day"] <= (101 if case == "Late" else 3):
            assert not r["rookie"]

with (folder / "summary.csv").open("w", newline="", encoding="utf8") as f:
    out = csv.writer(f)
    out.writerow("case,mode,done,profit,score,servedPct,maxPct,changes,rookieRuns,medianDay,leaveStart,leaveEnd,fatigue".split(","))
    for case, mode in dict.fromkeys(k[:2] for k in runs):
        group = [rows for k, rows in runs.items() if k[:2] == (case, mode)]
        assert len(group) == 9
        def total(field):
            return sum(r[field] for rows in group for r in rows)
        first = [next(r["day"] for r in rows if r["rookie"])
                 for rows in group if any(r["rookie"] for r in rows)]
        share = mean(rows[-1]["maxLoad"]/sum(r["done"] for r in rows) for rows in group)
        leave = [sum(rows[i]["awayPicks"] for rows in group) for i in (100, 159)] if case == "Leave" else ["-", "-"]
        line = [case, mode, round(total("done")/9, 1), round(total("profit")/9),
                round(total("score")/total("done"), 2), round(100*total("served")/total("requests"), 2),
                round(100*share, 2), round(total("changes")/9, 1), len(first),
                median(first) if first else "-", *leave, round(total("fatigue")/total("staff"), 2)]
        out.writerow(line)
        print(*line)
