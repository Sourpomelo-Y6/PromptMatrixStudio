"""Compare the production policy selection with the independent Stage 14-C runs."""
import csv
import re
import sys
from itertools import product
from pathlib import Path


def records(name, stage):
    if not re.fullmatch(stage + "-[0-9a-f]{32}", name):
        raise ValueError(name)
    path = Path(__file__).resolve().parents[1] / "TestResults" / name / "days.csv"
    with path.open(encoding="utf-8-sig") as stream:
        for row in csv.DictReader(stream):
            key = tuple(row[k] for k in ("seed", "assets", "size", "day", "mode", "policy"))
            yield key, row


expected = set()
for seed, assets, size, day in product(("1", "42", "99"), ("Standard", "Single", "MatchOnly"),
                                       ("2", "4", "5"), range(1, 366)):
    for mode, policy in product(("fixed", "year"), ("Standard", "Queue", "Price")):
        if mode != "fixed" or policy != "Standard":
            expected.add((seed, assets, size, str(day), mode, policy))

reference = {}
for key, row in records(sys.argv[2], "14C"):
    if key in expected:
        if key in reference:
            raise ValueError(("Duplicate reference", key))
        reference[key] = row
if set(reference) != expected:
    raise ValueError("Incomplete Stage 14-C reference")
for key, row in records(sys.argv[1], "14E"):
    before = reference.pop(key)
    if row != before:
        raise ValueError((key, before, row))
if reference:
    raise ValueError(("Missing day", next(iter(reference))))
print(f"PASS {len(expected)} daily records (81 continuous years, 54 fixed-morning comparisons)")
