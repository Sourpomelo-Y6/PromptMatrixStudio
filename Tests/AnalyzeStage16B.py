import csv
import statistics
import sys
from collections import defaultdict
from pathlib import Path

folder = Path(__file__).resolve().parents[1] / "TestResults" / sys.argv[1]
if folder.resolve().parent != Path(__file__).resolve().parents[1] / "TestResults" or not folder.name.startswith("16B-"):
    raise ValueError("Expected 16B run directory")
runs = defaultdict(list)
with (folder / "days.csv").open(encoding="utf-8-sig") as source:
    for row in csv.DictReader(source):
        key = row.pop("mode"), row.pop("seed"), row.pop("policy")
        runs[key].append({k: int(v) for k, v in row.items()})
assert len(runs) == 63
for (mode, seed, policy), rows in runs.items():
    assert [r["day"] for r in rows] == list(range(1, 1001))
    for r, control in zip(rows, runs["Binary", seed, policy]):
        assert r["done"] + r["lost"] == control["done"] + control["lost"]
        assert 0 <= r["served"] <= r["requests"] <= r["done"]
        assert 0 <= r["score"] <= 100 * r["done"]

with (folder / "summary.csv").open("w", newline="", encoding="utf-8") as out:
    writer = csv.writer(out)
    writer.writerow("day,mode,done,lost,sales,profit,meanScore,requestPct,servedPct,changes,rookieRuns,medianDay,maxSharePct,fatigue,level,altScore,first".split(","))
    for day in (30, 100, 365, 1000):
        for mode in dict.fromkeys(k[0] for k in runs):
            group = [rows[:day] for k, rows in runs.items() if k[0] == mode]
            assert len(group) == 9
            def total(k):
                return sum(r[k] for rows in group for r in rows)
            def avg(k):
                return round(total(k) / len(group), 1)
            rookie = [next(r["day"] for r in rows if r["rookie"]) for rows in group if any(r["rookie"] for r in rows)]
            share = statistics.mean(rows[-1]["maxLoad"] / sum(r["done"] for r in rows) for rows in group)
            result = [day, mode, avg("done"), avg("lost"), avg("sales"), avg("profit"),
                      round(total("score") / total("done"), 2), round(100*total("requests") / total("done"), 2),
                      round(100*total("served") / total("requests"), 2), avg("changes"), len(rookie),
                      statistics.median(rookie) if rookie else "-", round(100*share, 2),
                      round(total("fatigue") / total("staff"), 2),
                      round(statistics.mean(rows[-1]["levels"]/15 for rows in group), 2),
                      round(total("alternativeScore") / (total("requests")-total("served")), 2), avg("first")]
            writer.writerow(result)
            print(*result)
