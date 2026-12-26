"""Summarize the paired 15-C trials and verify the shared 15-B controls."""
import csv
import sys
from pathlib import Path
from collections import defaultdict

def read(folder, name):
    with (Path(folder)/name).open(encoding="utf-8-sig") as file:
        yield from csv.DictReader(file)

def key(r):
    return r["seed"], r["policy"], r["day"]

groups = defaultdict(dict)
for row in read(sys.argv[1], "days.csv"):
    group = groups[row["mode"]]
    assert key(row) not in group
    group[key(row)] = row
assert len(groups) == 10
control = groups["None5"]
assert len(control) == 3285
for group in groups.values():
    assert group.keys() == control.keys()
if len(sys.argv)>2:
    matches = 0
    for row in read(sys.argv[2], "days.csv"):
        mode = {"None":"None5", "HalfSpeed":"Speed5"}.get(row["mode"])
        if mode:
            assert groups[mode][key(row)] == dict(row, mode=mode)
            matches += 1
    assert matches == 6570
    print("15B matched", matches)

caps = defaultdict(int)
for row in read(sys.argv[1], "staff.csv"):
    if row["day"] == "365":
        caps[row["mode"]] += int(row["capped"])
print("mode done net satisfaction fatigue capped boosts")
for mode, group in sorted(groups.items()):
    def total(field):
        return sum(int(r[field]) for r in group.values())
    print(mode, round(total("done")/9,1), round(total("net")/9),
          round(total("score")/total("done"),2), round(total("fatigue")/total("n"),2),
          caps[mode],total("boosts"))
