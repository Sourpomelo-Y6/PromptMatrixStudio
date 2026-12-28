"""Check both format 11 runs against one another, the prior format and the stage 18-C rules."""
from collections import Counter, defaultdict
from fractions import Fraction
import sys
from CompareStage17I import check_year, check_growth, check_pairs, rows, run

KINDS = "Volume Comfort Profit Black Team Growth Regular Quality Request".split()
BADGES = "Open Year Thousand Discover Loyal Favorite Mentor Flyer Seasons Steady Small Large".split()
TARGETS = {(7, 4):(47, 87, 18000), (7, 5):(48, 90, 18500),
           (30, 4):(200, 87, 77000), (30, 5):(205, 90, 78500)}


def fields(value):
    return value.split(";") if value else []


def totals(days):
    def add(key):
        return sum(d[key] for d in days)
    return (len(days), max((d["Seats"] for d in days), default=0),
            *(add(k) for k in ("Net","Visits","Done","Score","Wait","Regular","Requests","Met")),
            sum(d["Staff"] >= 2 for d in days), sum(d["Net"] > 0 for d in days),
            len(set().union(*(d["Grown"] for d in days))))


def verdict(kind, n, values):
    elapsed, seats, net, visits, done, score, _, regular, req, met, team, black, growth = values
    volume, rate, profit = TARGETS[n, seats]
    limits = [volume, rate, profit, n, 5 if n == 7 else 22, 2 if n == 7 else 3, 70, 80, 40]
    index = KINDS.index(kind)
    samples = {"Comfort":(visits,4*n), "Regular":(done,3*n), "Quality":(done,3*n), "Request":(req,n)}
    actual = [done, Fraction(100*done,visits or 1), net, black, team, growth, Fraction(100*regular,done or 1),
              Fraction(score,done or 1), Fraction(100*met,req or 1)][index]
    won = actual >= limits[index]
    if elapsed < n and not (kind in ("Team","Growth") and won):
        return "Active", None
    if kind in samples and samples[kind][0] < samples[kind][1]:
        return "Insufficient", None
    return ("Achieved" if won else "Missed"), (-elapsed if kind in ("Team","Growth") else actual)


def verify(folder, length):
    ledger, goals, ads, pairs, training = [rows(folder/(name+".csv")) for name in
                                         ("year","goals","campaign","pairs","training")]
    assert len(goals) == len(ledger) == len(ads) == length
    assert len(pairs) == 20*length and len(training) == 5*length-2
    levels, growth = {}, defaultdict(set)
    for r in training:
        name = r["Employee"]
        level = sum(int(r[k]) for k in ("Service","Stamina","Speed"))
        if level > levels.get(name,60):
            growth[int(r["Day"])].add(name)
        levels[name] = level
    data, finished, records, badges = [], [], {}, {}
    outcomes, kinds, favorite, satisfied = Counter(), Counter(), Counter(), Counter()
    active, wins, seasons, trained = {}, Counter(), set(), set()
    title, completed, promo, next_id = "", 0, 0, 1
    for day,(row,g,ad) in enumerate(zip(ledger,goals,ads),1):
        assert int(g["Day"]) == day
        if day==2 or day%60==0:
            title = max(badges, key=lambda k:(badges[k],-BADGES.index(k)))
        elif day%60==45:
            title = ""
        assert g["Title"] == title, day
        d = {k:int(row[k]) for k in ("Net","Visits","Done")}
        d.update({k:int(g[k]) for k in ("Score","Wait","Regular","Requests","Met","Staff","Seats")})
        d["Grown"] = growth[day]
        assert d["Seats"] == (4 if day<15 else 5) and set(fields(g["Grown"])) == growth[day]
        group = pairs[(day-1)*20:day*20]
        assert d["Staff"] == len({p["Employee"] for p in group if int(p["Done"])})
        assert d["Regular"] == sum(int(p["Done"]) for p in group if satisfied[p["Guest"]]>=3)
        satisfied.update({p["Guest"] for p in group if int(p["Satisfied"])})
        assert d["Requests"] == sum(int(p["Done"]) for p in group if p["Preferred"])
        served = Counter()
        for p in group:
            if p["Preferred"] == p["Employee"]:
                served[p["Employee"]] += int(p["Done"])
        assert served == Counter(fields(g["Favorite"])) and sum(served.values()) == d["Met"]
        favorite.update(served)
        data.append(d)
        window = data[-30:]
        days,seats,_,v,c,s,w,r,q,m,_,black,_ = totals(window)
        scores = (s//c if c>=3*days else None,
                  int(Fraction(80*c,v)+max(0,20-Fraction(5*w,c))) if v>=4*days and c>=3*days else None,
                  int(Fraction(30*r,c)+Fraction(70*m,q)) if q>=days and c>=3*days else None,
                  min(100,2400*c//(TARGETS[30,seats][0]*days)) if v>=4*days else None)
        assert scores == tuple(int(g[k]) if g[k] else None for k in ("Quality","Comfort","Support","Popularity")), day
        completed += d["Done"]
        trained.update(growth[day])
        promo += ad["Routes"].count("Advertisement:Completed:")
        if int(ad["EventCost"]):
            seasons.add(ad["Season"])
        # All four fixture guests first visit on the opening day.
        unlock = [True,day>=365,completed>=1000,True,max(satisfied.values(),default=0)>=3,
                  max(favorite.values(),default=0)>=100,len(trained)>=3,promo>=100,len(seasons)==4,
                  black==30,False,day>=44 and c>=205 and 100*c>=90*v]
        new = {name for name,ok in zip(BADGES,unlock) if ok and name not in badges}
        assert set(fields(g["NewAwards"])) == new, (day,new)
        badges.update({k:day for k in new})
        assert fields(g["Badges"]) == [f"{name}:{badges[name]}" for name in BADGES if name in badges]
        if day==1 or day%91==0:
            if 7 not in active:
                active[7] = (next_id,"Black",day)
                next_id += 1
            ident,kind,start = active.pop(7)
            finished.append(":".join(map(str,[ident,kind,7,start,day,"Abandoned",*totals(data[start-1:-1])])))
            outcomes["Abandoned"] += 1
        results = fields(g["Results"])
        assert len(results)==2
        for n,slot,text in zip((7,30),("Short","Medium"),results):
            if n not in active:
                kind = KINDS[(kinds[n]+(4 if n==7 else 0))%9]
                if kind=="Growth" and sum(value<300 for value in levels.values()) < (2 if n==7 else 3):
                    kind="Team"
                active[n]=(next_id,kind,day)
                next_id+=1
            ident,kind,start=active[n]
            values=totals(data[start-1:])
            status,metric=verdict(kind,n,values)
            end="" if status=="Active" else day
            expected=":".join(map(str,[ident,kind,n,start,end,status,*values]))
            assert text==expected,(day,text,expected)
            assert g[slot]==(expected if not end else "-")
            if end:
                active.pop(n)
                finished.append(expected)
                kinds[n]+=1
                outcomes[status]+=1
                if status=="Achieved":
                    key=(KINDS.index(kind),n,values[1])
                    wins[key]+=1
                    if key not in records or metric>records[key][0]:
                        records[key]=(metric,ident)
        assert fields(g["Finished"])==finished, day
        assert fields(g["Best"])==[f"{records[k][1]}:{wins[k]}" for k in sorted(records)], day
        if day in (30,100,365,1000):
            print(day,"scores",scores,"finished",len(finished),dict(outcomes),"personal bests",len(records),"badges",badges)
    assert set(a.split(":")[1] for a in finished)==set(KINDS)
    print("PASS",length,"daily reputation, challenges, records, awards and titles")


def strategies(folder):
    counts = defaultdict(Counter)
    seen = set()
    for r in rows(folder/"windows.csv"):
        key = (r["Guests"],r["Seats"],r["Mode"],int(r["Duration"]),r["Kind"])
        window = (*key,r["Seed"],int(r["Day"]))
        assert window not in seen and window[-1] % key[3] == 0 and 0 < window[-1] <= 365
        seen.add(window)
        assert r["Result"] in ("Locked","Achieved","Insufficient","Missed")
        counts[key][r["Result"]] += 1
    assert len(seen) == 216 * (52+12) * 9
    modes = "base price quality fast regular train ads spread quiet".split()
    for n in (7,30):
        for guests in ("4","32"):
            for seats in "2345":
                for mode in modes:
                    for kind in KINDS:
                        c = counts[guests,seats,mode,n,kind]
                        assert sum(c.values()) == 3*(365//n)
        for kind in KINDS:
            assert any(c["Achieved"] for k,c in counts.items() if k[3:] == (n,kind)), (n,kind)
    print("PASS",len(seen),"window verdicts; 32 guests, 5 seats, 30 days, wins/eligible",*KINDS)
    for mode in modes:
        outcomes = [counts["32","5",mode,30,k] for k in KINDS]
        print(mode,*(f"{c['Achieved']}/{36-c['Locked']}" for c in outcomes))


if __name__=="__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    if sys.argv[1]=="--wide":
        strategies(run(sys.argv[2],"18I-wide"))
        sys.exit()
    daily=run(sys.argv[1],"18I-year")
    verify(daily,365)
    if len(sys.argv)>2:
        player=run(sys.argv[2],"18IP",12)
        check_year(daily,player,goal_details=True)
        check_growth(daily,player)
        check_pairs(daily,player)
        assert rows(daily/"goals.csv")==rows(player/"goals.csv")[:365]
        verify(player,1000)
        if len(sys.argv)>3:
            prior=run(sys.argv[3],"17IP",12)
            for name in ("year","training","pairs","campaign"):
                def without_generation(path):
                    return [{k:v for k,v in r.items() if k!="Generation"} for r in rows(path/(name+".csv"))]
                assert without_generation(prior)==without_generation(player), name
            print("PASS format 10 vs 11, 1000 days unchanged except generation")
