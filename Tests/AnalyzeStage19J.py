import sys
from statistics import mean
from CompareStage14I import rows, run

data = rows(run(sys.argv[1],"19J")/"results.csv")
assert len(data)==765
print("team variant top delta over3 switches held met satisfaction net done busiest")
for team in ("regular","mix","rotate"):
    group = {(r["variant"],int(r["seed"])):r for r in data if r["team"]==team}
    for variant in ("none","style","skill","current","comfort4","none2","margin2","spread","noneSpread"):
        seeds = [1,42,99,*range(100,112)]
        def share(v,i):
            r = group[v,i]
            return 100*int(r["top"])/int(r["requests"])
        def total(k):
            return sum(int(group[variant,i][k]) for i in seeds)
        diff = [share(variant,i)-share("none",i) for i in seeds]
        print(team,variant,*(round(x,2) for x in (
            mean(share(variant,i) for i in seeds),mean(diff),sum(x>3 for x in diff),
            total("changes")/15,total("held")/15,100*total("met")/total("requests"),
            total("score")/total("done"),total("net")/15,total("done")/15,
            100*total("busiest")/total("done"))))
        if variant=="current":
            print("review",round(mean(diff[3:]),3),sum(x>3 for x in diff[3:]))

    for v in ("current","spread","noneSpread"):
        test = range(200,230)
        delta = [share(v,i)-share("none",i) for i in test]
        def amount(key):
            return sum(int(group[v,i][key]) for i in test)
        print("holdout",team,v,round(mean(delta),3),sum(x>3 for x in delta),
              round(amount("changes")/30,2),round(100*amount("met")/amount("requests"),2),
              round(amount("net")/30),round(amount("done")/30,2))
