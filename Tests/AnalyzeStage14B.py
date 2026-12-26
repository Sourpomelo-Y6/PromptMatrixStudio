"""Summarize a completed VerifyStage14B run using only its daily records."""
import csv
import re
import sys
from collections import Counter, defaultdict
from itertools import product
from pathlib import Path

if not re.fullmatch(r"14B-[0-9a-f]{32}", sys.argv[1]):
    raise ValueError("Expected a 14B run name")
root = Path(__file__).resolve().parents[1] / "TestResults" / sys.argv[1]
policies = ("Standard", "NoSwitch", "Fast", "Price")
assets = ("Standard", "Single", "MatchOnly")
groups = defaultdict(Counter)
rows = {}
with (root / "days.csv").open(encoding="utf-8-sig") as source:
    reader = csv.DictReader(source)
    fields = reader.fieldnames[8:]
    for row in reader:
        key = tuple(row[k] for k in reader.fieldnames[:4] + ["mode", "policy"])
        assert key not in rows
        rows[key] = row

for seed, art, size, day in product(("1", "42", "99"), assets, ("2", "4", "5"), range(1, 366)):
    case = (seed, art, size, str(day))
    base = rows[case + ("year", "Standard")]
    for mode, policy in product(("year", "fixed"), policies):
        row = base if policy == "Standard" else rows[case + (mode, policy)]
        if mode == "fixed":
            assert all(row[k] == base[k] for k in ("kind", "ready", "regular", "n", "cost"))
        if art == "MatchOnly" or (art == "Single" and policy == "NoSwitch"):
            assert all(row[k] == base[k] for k in reader.fieldnames[4:] if k not in ("mode", "policy"))
        values = {k: int(row[k]) for k in fields}
        assert values["n"] == sum(values[k] for k in ("done", "timeout", "full", "closing"))
        values.update(days=1, net=values["sales"] - values["cost"])
        slices = [("all", "all"), (size, "all"), (size, row["kind"])]
        if size == "5" and row["ready"] == "True":
            slices.extend([("equipped", "all"), ("equipped", row["kind"])])
        for staff, kind in slices:
            groups[mode, art, staff, kind, policy].update(values)
        groups[mode, art, size, "seed" + seed, policy].update(values)

assert len(rows) == 27 * 365 * 7
with (root / "summary.csv").open("w", newline="", encoding="utf-8") as out:
    writer = csv.writer(out)
    writer.writerow(["mode", "assets", "size", "kind", "policy", *fields, "days", "net",
                     "feePerDone", "stepsPerDone", "scorePerDone"])
    for key, v in sorted(groups.items()):
        writer.writerow([*key, *(v[k] for k in fields), v["days"], v["net"],
                         *(round(v[k] / v["done"], 2) for k in ("sales", "steps", "score"))])
print("PASS", len(rows), "simulated days,", len(groups), "groups")
