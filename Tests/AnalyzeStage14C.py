"""Check Stage 14-C against a 14-B baseline and summarize the paired experiments."""
import csv
import re
import sys
from collections import Counter, defaultdict
from itertools import product
from pathlib import Path


def read(stage, name):
    if not re.fullmatch(stage + "-[0-9a-f]{32}", name):
        raise ValueError(name)
    root = Path(__file__).resolve().parents[1] / "TestResults" / name
    rows = {}
    with (root / "days.csv").open(encoding="utf-8-sig") as source:
        for r in csv.DictReader(source):
            if stage == "14B" and r["policy"] not in ("Standard", "Price"):
                continue
            key = tuple(r[k] for k in ("seed", "assets", "size", "day", "mode", "policy"))
            assert key not in rows
            rows[key] = r
    return root, rows


root, rows = read("14C", sys.argv[1])
_, reference = read("14B", sys.argv[2])
assert len(reference) == 27 * 365 * 3
assert all(rows[k] == v for k, v in reference.items())
policies = ("Standard", "Price", "Queue", "Late", "Both", "Finish", "AdaptMatch")
fields = "n done timeout full closing steps score regular sales cost".split()
groups = defaultdict(Counter)


def add(key, row):
    v = {k: int(row[k]) for k in fields}
    assert v["n"] == sum(v[k] for k in ("done", "timeout", "full", "closing"))
    v.update(days=1, net=v["sales"] - v["cost"])
    groups[key].update(v)


for seed, art, size, day in product(("1", "42", "99"), ("Standard", "Single", "MatchOnly"),
                                    ("2", "4", "5"), range(1, 366)):
    case = (seed, art, size, str(day))
    base = rows[case + ("year", "Standard")]
    for mode, policy in product(("year", "fixed"), policies):
        row = base if policy == "Standard" else rows[case + (mode, policy)]
        if mode == "fixed":
            assert all(row[k] == base[k] for k in ("kind", "ready", "regular", "n", "cost"))
        if art == "MatchOnly":
            assert all(row[k] == base[k] for k in fields)
        if art == "Single" and policy == "AdaptMatch":
            assert row == dict(rows[case + (mode, "Price")], policy=policy)
        slices = [("all", "all"), (size, "all"), (size, row["kind"]), (size, "seed" + seed)]
        if size == "5" and row["ready"] == "True":
            slices.append(("equipped", "all"))
        for staff, kind in slices:
            add((mode, art, staff, kind, policy), row)
    if size == "2":
        for mask in range(8):
            key = ("year", "Price") if mask == 7 else ("fixed", "Price" if not mask else f"Mix{mask}")
            row = rows[case + key]
            assert row["cost"] == rows[case + ("year", "Price" if mask & 1 else "Standard")]["cost"]
            for cohort in ("all", "seed" + seed):
                add(("cross", art, size, cohort, mask), row)

assert len(rows) == (27 * 13 + 9 * 6) * 365
# Recheck the decision criteria against individual years, not just aggregate totals.
for size, seed in product(("2", "4", "5"), ("1", "42", "99")):
    def annual(policy):
        return groups["year", "Standard", size, "seed" + seed, policy]
    assert annual("Queue")["done"] > annual("Standard")["done"]
    assert annual("Price")["net"] > annual("Standard")["net"]
    assert annual("Queue")["regular"] > 0

for mask in range(8):
    assert groups["cross", "Standard", "2", "all", mask]["done"] == (3950 if mask & 1 else 3396)

with (root / "summary.csv").open("w", newline="", encoding="utf-8") as out:
    writer = csv.writer(out)
    writer.writerow(["mode", "assets", "size", "kind", "policy", *fields, "days", "net",
                     "feePerDone", "stepsPerDone", "scorePerDone"])
    for key, v in sorted(groups.items()):
        writer.writerow([*key, *(v[k] for k in fields), v["days"], v["net"],
                         *(round(v[k] / v["done"], 2) for k in ("sales", "steps", "score"))])
print("PASS", len(rows), "days,", len(reference), "baseline rows,", len(groups), "groups")
