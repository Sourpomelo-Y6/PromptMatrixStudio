import csv
import sys
from collections import defaultdict
from pathlib import Path
from statistics import mean
from time import perf_counter

root = Path(__file__).resolve().parents[1] / 'TestResults'
run = (root / sys.argv[1]).resolve()
if run.parent != root.resolve() or not run.name.startswith('18B-'):
    raise ValueError('expected TestResults/18B-*')
groups = defaultdict(list)
with (run / 'days.csv').open() as f:
    for row in csv.DictReader(f):
        key = int(row['guests']), int(row['size']), int(row['seed']), row['mode']
        groups[key].append({k: int(v) if k not in ('season','mode') else v for k,v in row.items()})
assert len(groups) == 162


def metrics(rows):
    def total(k):
        return sum(r[k] for r in rows)
    done, visits, req = map(total, ('done','visits','requests'))
    return dict(net=total('net'), done=done, visits=visits, sat=total('sat')/done if done else None,
                complete=100*done/visits if visits else None, wait=total('wait')/done if done else None,
                regular=total('regular'), requests=req, met=100*total('met')/req if req else None,
                new=total('uniqueNew'), levels=rows[-1]['levels'], team=sum(r['team']>=3 for r in rows),
                events=total('events'), ads=total('ads'), black=int(all(r['net']>0 for r in rows)))


def save(name, records):
    with (run / (name+'.csv')).open('w', newline='') as f:
        w = csv.DictWriter(f, fieldnames=records[0])
        w.writeheader()
        w.writerows(records)


periods, windows, seasons = [], [], []
for (guests,size,seed,mode), rows in groups.items():
    key = dict(guests=guests,size=size,seed=seed,mode=mode)
    assert len(rows)==(1000 if seed==42 else 365)
    assert all(r['day']==i and 0<=r['met']<=r['requests']<=r['done']<=r['visits']
               and r['wait']>=0 for i,r in enumerate(rows,1))
    assert sum(r['uniqueNew'] for r in rows)==guests
    for n in (7,30,90,365,1000):
        if n<=len(rows):
            periods.append(dict(**key,n=n,**metrics(rows[:n])))
    for n in (7,30):
        for end in range(n,len(rows)+1,n):
            m=metrics(rows[end-n:end])
            windows.append(dict(**key,n=n,end=end,**m,
                quality=int(m['sat']>=80) if m['done']>=3*n else None,
                comfort=int(m['complete']>=90) if m['visits']>=4*n else None,
                support=int(m['met']>=40) if m['requests']>=n else None,
                popular=int(m['done']*30>=200*n), profit=int(m['net']>=2500*n)))
    for season in ('Spring','Summer','Autumn','Winter'):
        sample=[r for r in rows[:360] if r['season']==season and r['active']]
        assert len(sample)==9
        seasons.append(dict(**key,season=season,**metrics(sample)))
save('periods',periods)
save('windows',windows)
save('seasons',seasons)


def report(records, keys, fields):
    bins=defaultdict(list)
    for r in records:
        bins[tuple(r[k] for k in keys.split())].append(r)
    print(keys, 'count', fields)
    for key, items in sorted(bins.items()):
        print(*key,len(items),*(round(mean(r[k] for r in items if r[k] is not None),3)
                                for k in fields.split()))


report([r for r in periods if r['n']==365],'mode','net done sat complete met wait levels')
for n in (7,30):
    sample=[r for r in windows if r['n']==n and r['end']<=365]
    print(n,'missing',*[sum(r[k] is None for r in sample) for k in ('quality','comfort','support')])
    report(sample,'size','quality comfort support popular profit black')
    report([r for r in sample if r['end']==n],'guests','requests new')
report([r for r in seasons if r['mode']=='ads'],'season','events net complete')
report([r for r in periods if r['n']==365 and r['mode'] in ('base','spread','quiet')],'size mode','net done')
for g in (4,32):
    print(g,'last new day',max(r['day'] for key,rows in groups.items() if key[0]==g for r in rows if r['uniqueNew']))
long=[rows for rows in groups.values() if len(rows)==1000]
print('final levels',min(rows[-1]['levels'] for rows in long),max(rows[-1]['levels'] for rows in long))
print('last30 team days',min(metrics(rows[-30:])['team'] for rows in long))
for n in (30,1000):
    start=perf_counter()
    for rows in long:
        for _ in range(20):
            metrics(rows[-n:])
    print(n,'ms',round((perf_counter()-start)*1000/(20*len(long)),4))

for size in (3,4,5):
    sample=[r for r in windows if r['size']==size and r['n']==30 and r['end']<=365]
    for field,limits in [('complete',(70,75,80,85,90)),('done',(160,170,180,190,200,210,220)),('net',(60000,65000,70000,75000,80000))]:
        print(size,field,[(limit,round(100*mean(r[field]>=limit for r in sample),1)) for limit in limits])
for n in (7,30):
    for g in (4,32):
        sample=[r for r in windows if r['n']==n and r['end']==n and r['guests']==g]
        print('first missing',n,g,sum(r['support'] is None for r in sample))
