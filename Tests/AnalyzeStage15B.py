import csv
import sys
from pathlib import Path
from collections import defaultdict
from statistics import mean

root = Path(sys.argv[1])
def rows(path):
    with path.open(encoding="utf-8-sig") as f:
        yield from csv.DictReader(f)

days = defaultdict(list)
staff = defaultdict(list)
baseline = {}
for r in rows(root/"days.csv"):
    days[r["mode"]].append(r)
    if r["mode"] == "None":
        baseline[r["seed"],r["policy"],r["day"]] = int(r["done"]),int(r["net"])
for r in rows(root/"staff.csv"):
    staff[r["mode"],int(r["day"])].append(r)
    assert all(0 <= int(r[a]) <= 80 for a in "qst")
assert len(days)==13 and len(baseline)==3285
if len(sys.argv)>2:
    for r in rows(Path(sys.argv[2])):
        if (r["assets"],r["size"],r["mode"])==("Standard","5","year"):
            policy={"Queue":"Turnover","Price":"UnitPrice"}.get(r["policy"],r["policy"])
            assert baseline.pop((r["seed"],policy,r["day"]))==(int(r["done"]),int(r["sales"])-int(r["cost"]))
    assert not baseline
    print("14E matched 3285 days")
for mode,data in days.items():
    assert len(data)==3285
    def total(k):
        return sum(int(r[k]) for r in data)
    def delta(p):
        def net(m):
            return sum(int(r["net"]) for r in days[m] if r["policy"]==p)
        return round(100*(net(mode)/net("None")-1),2)
    print(mode,round(total("done")/9,1),round(total("net")/9),round(total("score")/total("done"),2),
          round(total("fatigue")/total("n"),2),round(total("steps")/total("done"),2),total("boosts"),
          [delta(p) for p in ("Standard","Turnover","UnitPrice")])
    for day in [7,30,100,365]:
        group=staff[mode,day]
        assert len(group)==45
        if day==365 or mode in ("Talent","Quality","Linear"):
            print(day,[round(20+mean(int(r[a]) for r in group),1) for a in "qst"],
                  sum(int(r["capped"]) for r in group),min(sum(int(r[a]) for a in "qst") for r in group))
# Fixed-load projection for one generalist. No simulated sales beyond day 365.
for xp in (5,10,15,20):
    for share in (20,33,60):
        points=xp*1000*share*108//10000
        gain=0
        while gain<80 and points>=10+gain:
            points-=10+gain
            gain+=1
        print("1000",xp,share,20+gain)
