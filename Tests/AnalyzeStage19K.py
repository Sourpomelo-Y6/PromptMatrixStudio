"""Paired concentration and replay checks for isolated stage 19-K runs."""
from statistics import mean
from collections import Counter
from CompareStage14I import rows, run
from CompareStage18I import verify
import sys

if not __debug__:
    raise RuntimeError("Enable assertions")
if len(sys.argv)!=7:
    raise ValueError("Expected wide, legacy, candidate, prior, daily legacy and daily candidate folders")
data = rows(run(sys.argv[1],"19K")/"results.csv")
assert len(data)==1776
for days,n in (("365",216),("1000",6)):
    def group(team,variant):
        result = {(r["guests"],r["seats"],r["mode"],r["seed"]):r for r in data
                  if r["team"]==team and r["variant"]==variant and r["days"]==days}
        assert len(result)==n
        return result
    base = group("mix","none")
    def share(r):
        return 100*int(r["top"])/int(r["requests"])
    for team in ("mix","rotate","regular"):
        for variant in ("none","noneSpread","current","spread"):
            if team!="mix" and variant.startswith("none"):
                continue
            sample = group(team,variant)
            assert sample.keys()==base.keys()
            def total(field):
                return sum(int(r[field]) for r in sample.values())
            def flags(control):
                excess = Counter(k[:3] for k in base if share(sample[k])-share(control[k])>3)
                return sum(excess.values()),sum(v>=2 for v in excess.values())
            print(days,team,variant,flags(base),flags(group("mix","noneSpread")),
                  *(round(x,3) for x in (mean(map(share,sample.values())),total("changes")/n,
                    100*total("met")/total("requests"),total("done")/n,total("score")/total("done"),
                    total("net")/n,100*total("busiest")/total("done"))))

legacy,candidate = (run(v,"19K-save") for v in sys.argv[2:4])
prior = run(sys.argv[4],"19IP",12)
for name in ("year","campaign","training","goals","personality","pairs"):
    def clean(folder):
        return [{k:v for k,v in row.items() if k!="Generation"} for row in rows(folder/(name+".csv"))]
    old = clean(legacy)
    assert old==clean(prior),name
    for path,daily in zip((legacy,candidate),sys.argv[5:]):
        part=clean(run(daily,"19K-save"))
        assert int(part[-1]["Day"])==365 and part==clean(path)[:len(part)],name
    assert len(old)==len(clean(candidate))
    print("PASS",name,len(old))
for folder in (legacy,candidate):
    verify(folder,1000)
    entries = rows(folder/"personality.csv")
    counts = Counter()
    for r in entries:
        counts[r["Employee"]]+=int(r["Requests"])
    print(folder.name,counts,sum(int(r["Met"]) for r in entries),sum(counts.values()))
