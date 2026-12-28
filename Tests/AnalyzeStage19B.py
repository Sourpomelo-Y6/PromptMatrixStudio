"""Run with paths to wide/business.csv, long/business.csv and 18I/windows.csv."""
import csv
import sys
from collections import Counter
from pathlib import Path
from statistics import mean

root = Path(__file__).resolve().parents[1] / 'TestResults'


def read(path):
    path = Path(path).resolve()
    if not path.is_relative_to(root.resolve()):
        raise ValueError('Use TestResults')
    with path.open(encoding='utf-8-sig', newline='') as stream:
        yield from csv.DictReader(stream)


stage_i = sys.argv[4:] == ['--stage19i']
stage_c = stage_i or sys.argv[4:] == ['--stage19c']
if sys.argv[4:] and not stage_c:
    raise ValueError('Expected --stage19c, --stage19i or no flag')


def load(path, days):
    rows = []
    for raw in read(path):
        r = {k: v if k in ('mode', 'profile') else int(v) for k, v in raw.items()}
        requests = [r[f'r{i}'] for i in range(1, 6)]
        staff = [r[f's{i}'] for i in range(1, 6)]
        r['req'] = sum(requests)
        r['top'] = max(requests) / r['req'] if r['req'] else None
        r['share'] = max(staff) / r['done']
        assert sum(staff) == r['done'] == sum(r[f'star{i}'] for i in range(4))
        assert r['days'] == days and r['met'] <= r['req'] <= r['done'] <= r['visits']
        if r['profile'] == 'proxy':
            assert r['fProxy'] == r['req'] - r['met']
        if r['profile'] == 'early':
            assert r['fEarly'] == r['done']
        if r['profile'] in ('new', 'mix', 'rotate'):
            assert r['fNew'] <= r['guests'] * (3 if stage_c else 1)
        rows.append(r)
    assert len({(key(r),r['level'],r['profile']) for r in rows}) == len(rows)
    return rows


def key(r):
    return tuple(r[k] for k in ('guests','seats','seed','mode'))


def check(rows, path):
    base = {key(r):r for r in rows if r['profile']=='none' and r['level']==20}
    assert len(base) == 216
    totals = Counter()
    for w in read(path):
        k = (int(w['Guests']),int(w['Seats']),int(w['Seed']),w['Mode'])
        col = w['Kind'] + w['Duration']
        totals[k,col] += w['Result']=='Achieved'
        totals[k,col+'Eligible'] += w['Result']!='Locked'
    assert len(totals)==216*9*2*2
    for (k,col),v in totals.items():
        assert base[k][col]==v, (k,col,v,base[k][col])
    print('18-I goal counts matched:',len(totals))


def report(rows):
    base = {key(r): r for r in rows if r['profile']=='none'}
    print('profile N meanNet wins done% satisfaction wait met% top% staff% levels quality profit request')
    for p in dict.fromkeys(r['profile'] for r in rows):
        group = [r for r in rows if r['profile']==p]
        assert len(group)==len(base)
        def total(k):
            return sum(r[k] for r in group)
        def ratio(k,d,factor=1):
            return round(factor*total(k)/total(d),3) if total(d) else '-'
        top = [r['top'] for r in group if r['top'] is not None]
        print(p,len(group),round(total('net')/len(group)),sum(r['net']>base[key(r)]['net'] for r in group),
              ratio('done','visits',100),ratio('sat','done'),ratio('wait','done'),ratio('met','req',100),
              round(100*mean(top),3) if top else '-',round(100*mean(r['share'] for r in group),3),
              round(total('levels')/len(group),1),
              *(str(total(k))+'/'+str(total(k+'Eligible')) for k in ['Quality30','Profit30','Request30']))


wide = load(sys.argv[1],365)
long = load(sys.argv[2],1000)
assert len(wide)==2016 and len(long)==(48 if stage_i else 16)
check(wide,sys.argv[3])
normal = [r for r in wide if r['level']==20]
report(normal)
if stage_i:
    assert {r['seed'] for r in long} == {1,42,99}
    flagged = []
    for dataset in (normal,long):
        base = {key(r):r for r in dataset if r['profile']=='none'}
        for profile in ('early','late','new','regular','proxy','mix','rotate'):
            group = [r for r in dataset if r['profile']==profile]
            def rate(records):
                return 100*sum(r['met'] for r in records)/sum(r['req'] for r in records)
            print('met delta',dataset[0]['days'],profile,round(rate(group)-rate(base.values()),3))
            by_case = {}
            for r in group:
                case = (r['guests'],r['seats'],r['mode'])
                by_case.setdefault(case,{})[r['seed']] = 100*(r['top']-base[key(r)]['top'])
            assert all(set(d)=={1,42,99} for d in by_case.values())
            for case,d in by_case.items():
                if sum(v>3 for v in d.values())>=2:
                    if dataset is normal:
                        flagged.append((profile,*case))
                    print('REVIEW top share',dataset[0]['days'],profile,*case,*(round(d[i],3) for i in (1,42,99)))
    with (Path(sys.argv[1]).resolve().parent/"cases.csv").open("w",newline="",encoding="utf-8") as stream:
        csv.writer(stream).writerows(flagged)
for p,k in zip(('early','late','new','regular','proxy'),('fEarly','fLate','fNew','fRegular','fProxy')):
    group=[r for r in normal if r['profile']==p]
    print(p,*(sum(r[c] for r in group) for c in [k,'done','cDirect','cMatch','cIntense','cOther']))
for l in (20,60,100):
    print('level',l)
    report([r for r in wide if r['level']==l and r['seats'] in (2,5) and r['guests']==32 and r['seed']==42])
for mode in ('base','regular'):
    print('1000 days',mode)
    report([r for r in long if r['mode']==mode])
for g in (4,32):
    for seats in (2,5):
        print('guests',g,'seats',seats)
        report([r for r in normal if r['guests']==g and r['seats']==seats])
for mode in sorted({r['mode'] for r in normal}):
    print(mode)
    report([r for r in normal if r['mode']==mode])
for metric in ('net','done','Quality30','Request30'):
    winners = Counter()
    for condition in {key(r) for r in normal}:
        group = [r for r in normal if key(r)==condition]
        best = max(r[metric] for r in group)
        leaders = [r['profile'] for r in group if r[metric]==best]
        winners[leaders[0] if len(leaders)==1 else 'tie'] += 1
    print(metric, winners)
