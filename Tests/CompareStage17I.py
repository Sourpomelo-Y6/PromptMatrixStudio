"""Reconcile format 10 runs and measure separate matched 32-guest trials."""
from collections import Counter
from statistics import mean
import sys
from CompareStage16I import check_growth, check_pairs, rows, run

PRICES = dict(Flyer=300, Social=300, Regulars=250, Large=600)
SEASONS = ("Spring", "Summer", "Autumn", "Winter")


def check_year(daily, player, *, goal_details=False):
    year = rows(player / "year.csv")
    ads = rows(player / "campaign.csv")
    assert len(year) == len(ads) == 1000
    for name, data in (("year", year), ("campaign", ads)):
        assert rows(daily / (name+".csv")) == data[:365], name
    cash, generation = 2500, 1
    outcomes, sources, charges, sales, counts = (Counter() for _ in range(5))
    for day, (r, c) in enumerate(zip(year, ads), 1):
        assert int(r["Day"]) == int(c["Day"]) == day and r["Detail"]
        assert int(r["Generation"]) > generation
        generation = int(r["Generation"])
        assert r["Policy"] == ("Standard", "Turnover", "UnitPrice")[(day-1)%3]
        season = SEASONS[((day-1)//30)%4]
        active = (day-1)%30 >= 27
        assert c["Season"] == season and c["Event"] == str(active)
        assert int(c["EventCost"]) == 300*active
        ad = c["Ad"]
        assert int(c["AdCost"]) == (0 if ad == "None" else PRICES[ad])
        assert c["Spread"] == str(day >= 5 and day%7 == 5)
        counts[ad] += 1
        counts["fallback"] += c["Fallback"] == "True"
        counts["trimmed"] += int(c["Trimmed"])
        counts["events"] += active
        counts["combined"] += active and ad != "None"
        routes = Counter()
        status = Counter()
        revenue = 0
        for receipt in c["Routes"].split(";"):
            source, result, paid = receipt.split(":")
            routes[source] += 1
            status[result] += 1
            revenue += int(paid)
            sales[source] += int(paid)
            assert result == "Completed" or int(paid) == 0
        assert sum(routes.values()) == int(r["Visits"]) and revenue == int(r["Sales"])
        for key, col in (("Natural", "Natural"), ("Advertisement", "Advertising"), ("Event", "Events")):
            assert routes[key] == int(c[col])
        assert routes["Advertisement"] + routes["Event"] <= 5
        assert routes["Event"] + int(c["Trimmed"]) == active*(4 if season=="Summer" else 3)
        assert status == Counter({("Completed" if k=="Done" else k): int(r[k])
                                  for k in ("Done", "Full", "Timeout", "Closing")})
        outcomes.update(status)
        sources.update(routes)
        charges["ad"] += int(c["AdCost"])
        charges["event"] += int(c["EventCost"])
        assert int(r["Purchase"]) == {2:500,10:1800,15:3000,20:800}.get(day, 0)
        assert int(r["Hiring"]) == 3000*(day==3)
        assert int(r["Maintenance"]) == sum(cost for start, cost in
            ((2,50),(10,20),(15,20),(20,5)) if day>=start)
        net = revenue-300-int(c["AdCost"])-int(c["EventCost"])-sum(
            int(r[k]) for k in ("Wages","Retainers","Hiring","Purchase","Maintenance"))
        cash += net
        assert int(r["Net"]) == net and int(r["Balance"]) == cash
        if day in (30,100,365,1000):
            print(day, "visits", sum(sources.values()), outcomes, sources, charges, sales, cash, generation)
        if day in (365,1000):
            path = daily if day==365 else player
            result = (path/"result.txt").read_text(encoding="utf-8-sig")
            assert result.startswith(f"PASS days={day} visits={sum(sources.values())} balance={cash} ")
            assert result.endswith(f"generation={generation}")
            if day==365:
                assert f"diskOperations={generation-1} " in result
    print(counts)
    times = rows(player/"timings.csv")
    operations = {"Reload","AdvanceSave","Analysis","SwitchUI"}
    if goal_details:
        operations.add("GoalDetails")
    assert len(times)==4*len(operations)
    for day in (30,100,365,1000):
        samples = [r for r in times if int(r["Day"])==day]
        assert {r["Operation"] for r in samples}==operations
        assert all(float(r["MaxMs"])>=float(r["MedianMs"])>0 for r in samples)
    print("PASS 365 identical campaign and ledger days, 1000 days reconciled")


def wide(root):
    for size in (3,5):
        baseline = {}
        for mode in "AUTR":
            values = []
            for seed in (1,42,99):
                prefix = f"{size}-1-{seed}-{mode}"
                logs = rows(root/(prefix+".csv"))
                staff = rows(root/(prefix+"-staff.csv"))
                assert len(logs)==1000 and len(staff)==5
                def total(key):
                    return sum(int(r[key]) for r in logs)
                for a,b in (("completed","done"),("requests","requests"),("met","served")):
                    assert sum(int(s[a]) for s in staff)==total(b)
                if mode=="A":
                    baseline[seed]=total("profit")
                assert int(logs[-1]["balance"])==2500+total("profit")
                values.append((total("profit")-baseline[seed], total("extra"), total("fee"),
                               total("done"), total("timeout")+total("closing")+total("full"),
                               100*total("served")/total("requests"),
                               100*max(int(s["requests"]) for s in staff)/total("requests")))
            print(size,mode, "net delta, added, cost, completed, departures, met%, top request%",
                  [round(mean(col),2) for col in zip(*values)], "deltas", [v[0] for v in values])


if __name__=="__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    if len(sys.argv)==4:
        daily=run(sys.argv[1],"17I-year")
        player=run(sys.argv[2],"17IP",12)
        check_year(daily,player)
        check_growth(daily,player)
        check_pairs(daily,player)
    elif len(sys.argv)!=2:
        raise SystemExit("Usage: CompareStage17I.py [year player] wide")
    wide(run(sys.argv[-1],"17I-wide"))
