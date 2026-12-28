"""Compare isolated format 12 runs against the frozen stage 18-I fixtures."""
from collections import defaultdict
from statistics import mean
import sys
from CompareStage18I import check_growth, check_pairs, check_year, rows, run, strategies, verify


def sums(records, keys):
    return {k: sum(int(r[k]) for r in records) for k in keys.split()}


def wide(folder, prior):
    neutral, mixed = folder/"neutral", folder/"mixed"
    assert rows(neutral/"windows.csv") == rows(prior/"windows.csv")
    print("PASS all neutral verdicts match stage 18-I")
    totals = []
    shares = []
    for path in (neutral, mixed, folder/"rotate"):
        strategies(path)
        data = rows(path/"days.csv")
        assert len(data) == 365*216
        groups = defaultdict(list)
        for row in data:
            groups[tuple(row[k] for k in ("guests", "size", "seed", "mode"))].append(row)
        assert len(groups) == 216
        result = {}
        for key, group in groups.items():
            assert [int(r["day"]) for r in group] == list(range(1,366))
            t = sums(group, "visits done net sat wait requests met")
            assert t["met"] <= t["requests"] <= t["done"] <= t["visits"]
            result[key] = t
        totals.append(result)
        staff = defaultdict(list)
        for row in rows(path/"staff.csv"):
            staff[tuple(row[k] for k in ("guests","size","seed","mode"))].append(row)
        assert staff.keys()==result.keys()
        distribution = {}
        for k,people in staff.items():
            assert len(people)==5
            for field in ("done","requests"):
                assert sum(int(p[field]) for p in people)==result[k][field]
            assert all(int(p["applied"])<=int(p["activated"])<=int(p["done"]) for p in people)
            distribution[k] = {f:100*max(int(p[f]) for p in people)/sum(int(p[f]) for p in people)
                               for f in ("work","done","requests")}
        shares.append(distribution)
        for f in ("work","done","requests"):
            values = [v[f] for v in distribution.values()]
            print(path.name,f,"mean/max top share",round(mean(values),3),round(max(values),3))
        print("activated",sums([p for group in staff.values() for p in group],"activated applied"))
        print(path.name, sums(data, "visits done net sat wait requests met"))
        for mode in sorted({k[3] for k in groups}):
            t = sums([r for k,r in result.items() if k[:2]==("32","5") and k[3]==mode],
                     "visits done net sat wait requests met")
            print(mode, t["done"], t["net"], round(t["sat"]/t["done"],2),
                  round(100*t["met"]/t["requests"],2), t["visits"]-t["done"])
    for i in (1,2):
        for field in ("work","done","requests"):
            changes = {k:shares[i][k][field]-shares[0][k][field] for k in shares[0]}
            print(i,field,"largest rise",max(changes,key=changes.get),round(max(changes.values()),3),
                  "largest drop",round(min(changes.values()),3))
    a,b,c = totals
    print("rotate wins on net",sum(c[k]["net"]>b[k]["net"] for k in b),"mixed wins",sum(c[k]["net"]<b[k]["net"] for k in b))
    assert a.keys() == b.keys()
    for key in ("done","net","met"):
        diffs = [b[k][key]-a[k][key] for k in a]
        print(key,"decrease/tie/increase",sum(x<0 for x in diffs),diffs.count(0),sum(x>0 for x in diffs),min(diffs),max(diffs))


def review(path):
    records = rows(path/"business.csv")
    def share(row):
        counts = [int(row[f"r{i}"]) for i in range(1,6)]
        assert 0 < sum(counts) <= int(row["done"])
        return 100*max(counts)/sum(counts)
    index = {(r["profile"],r["guests"],r["seats"],r["mode"],int(r["seed"])):share(r) for r in records}
    cases = [line.split(",") for line in (path/"cases.csv").read_text().splitlines()]
    assert len(records)==len(index)
    print(len(records),"trials",len(cases),"cases; mean delta, seeds >3pp, seeds <-3pp, min, max")
    for profile,g,s,m in cases:
        delta = [index[profile,g,s,m,i]-index["none",g,s,m,i] for i in range(100,112)]
        print(profile,g,s,m,round(mean(delta),3),sum(d>3 for d in delta),sum(d< -3 for d in delta),
              round(min(delta),3),round(max(delta),3))


def inspect(path):
    data = rows(path/"personality.csv")
    ledger = rows(path/"year.csv")
    goals = rows(path/"goals.csv")
    training = rows(path/"training.csv")
    assert len(data) == len(training) == 5*len(ledger)-2
    days, team = defaultdict(list), defaultdict(list)
    for r,t in zip(data,training):
        assert (r["Day"],r["Employee"],r["Done"]) == (t["Day"],t["Employee"],t["Completed"])
        assert int(r["Work"]) == (t["Shift"]!="Off")
        assert 0 <= int(r["Applied"]) <= int(r["Activated"]) <= int(r["Eligible"]) <= int(r["Done"])
        assert int(r["Backup"])+int(r["Met"]) <= int(r["Done"])
        days[r["Day"]].append(r)
        team[r["Employee"]].append(r)
    for d,g in zip(ledger,goals):
        t = sums(days[d["Day"]],"Done Requests Met Backup Score")
        assert t["Done"] == int(d["Done"]) and t["Backup"]+t["Met"] == t["Requests"]
        assert all(t[k]==int(g[k]) for k in ("Requests","Met","Score"))
    print(path.name, sums(ledger,"Visits Done Timeout Full Closing Net"), sums(goals,"Requests Met Score Wait"))
    print("Fatigue",sums(training,"Fatigue"),"off",sums(ledger,"Off"))
    for name,group in team.items():
        print(name,group[0]["Skill"],sums(group,"Work Done Eligible Activated Applied Requests Met Backup Score"))
    for start in (1,901):
        period = [r for r in data if int(r["Day"])>=start]
        if period:
            print("from",start,sums(period,"Eligible Activated Applied Normal Favorable Eager Confused Refuse Down"))


def years(daily, mixed, neutral, prior):
    for name in ("year","training","pairs","campaign","goals","personality"):
        records = rows(mixed/(name+".csv"))
        subset = rows(daily/(name+".csv"))
        assert subset == records[:len(subset)], name
        print("PASS",name,len(subset),"restart rows")
        if name != "personality":
            def baseline(folder):
                return [{k:v for k,v in r.items() if k!="Generation"} for r in rows(folder/(name+".csv"))]
            assert baseline(neutral) == baseline(prior), name
            print("PASS",name,len(records),"neutral rows")
    verify(daily,365)
    check_year(daily,mixed,goal_details=True)
    check_growth(daily,mixed)
    check_pairs(daily,mixed)
    for path in (neutral,mixed):
        verify(path,1000)
        inspect(path)
    assert all(r["Skill"]=="none" and r["Eligible"]=="0" for r in rows(neutral/"personality.csv"))
    assert {r["Skill"] for r in rows(mixed/"personality.csv") if int(r["Activated"])} == set("start focus welcome comfort backup".split())


if __name__=="__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    if sys.argv[1]=="--design":
        actual = rows(run(sys.argv[2],"19I-wide")/"business.csv")
        expected = rows(run(sys.argv[3],"19C-wide")/"business.csv")
        assert len(actual)==2016 and actual==expected
        print("PASS 2016 stage 19-C rows reproduced by the runtime")
    elif sys.argv[1]=="--review":
        review(run(sys.argv[2],"19I-review"))
    elif sys.argv[1]=="--wide":
        wide(run(sys.argv[2],"19I-wide"),run(sys.argv[3],"18I-wide"))
    else:
        years(run(sys.argv[1],"19I-year"),run(sys.argv[2],"19IP",12),
              run(sys.argv[3],"19IP",12),run(sys.argv[4],"18IP",12))
