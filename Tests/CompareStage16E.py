"""Compare all daily columns against the fixed-arrival Stage 16-C trials."""
import csv
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "TestResults"


def read_run(name, prefix):
    folder = (root / name).resolve()
    if folder.parent != root or not folder.name.startswith(prefix):
        raise ValueError(prefix)
    with (folder / "days.csv").open(encoding="utf-8-sig") as f:
        rows = list(csv.DictReader(f))
    return rows


reference = read_run(sys.argv[1], "16C-")
actual = read_run(sys.argv[2], "16E-")
expected = [r for r in reference if r["mode"] in ("Binary", "Stable")]
if len(reference) != 65700 or len(expected) != 32850 or len(actual) != len(expected):
    raise ValueError("Unexpected day count")
for index, (a, b) in enumerate(zip(expected, actual), 1):
    if a != b:
        raise ValueError((index, a, b))
for mode in ("Binary", "Stable"):
    rows = [r for r in actual if r["mode"] == mode]
    print(mode, len(rows), "days matched,", sum(int(r["done"]) for r in rows), "completed")
