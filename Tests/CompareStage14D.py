"""Compare isolated Debug measurements and daily results from Stage 14-D."""
import csv
import re
import sys
from pathlib import Path
from statistics import median


def run(name, pattern):
    if not re.fullmatch(pattern, name):
        raise ValueError(name)
    return Path(__file__).resolve().parents[1] / "TestResults" / name


def table(root, name):
    with (root / name).open(encoding="utf-8-sig", newline="") as source:
        return list(csv.DictReader(source))


baseline, current = (run(n, r"14D-[0-9a-f]{32}") for n in sys.argv[1:3])
player = run(sys.argv[3], r"13IP-[0-9a-f]{12}")
days = table(baseline, "year.csv")
assert len(days) == 1000 and days == table(current, "year.csv")
assert days[:365] == table(player, "year.csv")
assert int(days[364]["Balance"]) == 865050
for root, variant in ((baseline, "8e8b4da"), (current, "current"), (player, "player")):
    if root != player:
        assert (root / "variant.txt").read_text() == variant
    assert (root / "result.txt").read_text(encoding="utf-8-sig").startswith("PASS")
    times = table(root, "timings.csv")
    components = table(root, "parts.csv") if root != player else []
    for day in (30, 100, 365, 1000):
        if root == player and day == 1000:
            continue
        for op, label, fields in (("step", "AdvanceSave", ["serialize", "write"]),
                                  ("reload", "Reload", ["load", "morning", "replay", "other"])):
            timing, = [r for r in times if int(r["Day"]) == day and r["Operation"] == label]
            values = [variant, day, label, timing["Bytes"], timing["MedianMs"], timing["MaxMs"]]
            if root != player:
                samples = [r for r in components if int(r["day"]) == day and r["op"] == op]
                assert len(samples) == 3 if op == "reload" else len(samples) > 0
                for key in fields:
                    duration = median(float(r[key]) for r in samples)
                    assert duration > 0
                    values.append(f"{key}={duration:.3f}")
            print(*values)
print("PASS 1000 daily records and 365 Player records")
