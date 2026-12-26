import csv
import sys
from collections import defaultdict
from pathlib import Path
from statistics import mean, median

root = (Path(__file__).resolve().parents[1] / 'TestResults').resolve()
run = (root / sys.argv[1]).resolve()
if not __debug__ or run.parent != root or not run.name.startswith("13C-"):
    raise ValueError("Expected Debug trial folder (13C-...) and assertions enabled")


def read(path):
    with path.open(encoding='utf-8-sig', newline='') as f:
        yield from csv.DictReader(f)


def write(name, rows):
    with (run / name).open('w', encoding='utf-8', newline='') as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def total(days, field):
    return sum(d[field] for d in days)


trials = defaultdict(list)
for row in read(run / 'days.csv'):
    for k in row:
        if k not in ('assets', 'order', 'buy', 'match'):
            row[k] = int(row[k])
    key = tuple(row[k] for k in ('match', 'assets', 'seed', 'size', 'order'))
    days = trials[key]
    previous = days[-1]['cash'] if days else 2500
    assert previous >= row['cost'] and previous + row['sales'] - row['cost'] == row['cash']
    assert row['day'] == len(days)+1
    days.append(row)

busy = '--busy' in sys.argv
# Reprice comfort on the same dates. Reducing upkeep cannot invalidate funding.
reprice = '--comfort20' in sys.argv
if reprice:
    for series in trials.values():
        saving = 0
        for day in series:
            if day['buy'] == 'C' or saving:
                saving += 10
                day['cash'] += saving
                day['cost'] -= 10
    run = run / 'comfort20'
    run.mkdir(exist_ok=True)
assert len(trials) == (108 if busy else 594)
if len(sys.argv) > 2 and not busy and not sys.argv[2].startswith('--'):
    ref = (root / sys.argv[2]).resolve()
    assert ref.parent == root and ref.name.startswith('13B-')
    checked = 0
    for r in read(ref / 'balance.csv'):
        if r['Assets'] == 'Year':
            continue
        size = int(r['Target'])
        a = trials['False', r['Assets'], int(r['Seed']), size, 'H' if size == 5 else '']
        assert a[-1]['cash'] == int(r['Balance'])
        for field in ['Done', 'Recovery', 'Sales', 'Wages']:
            assert total(a, field.lower()) == int(r[field])
        checked += 1
    assert checked == 36
    print('Matched 36 reference scenarios')

rows = []
for (match, assets, seed, size, order), days in trials.items():
    assert len(days) == 365
    assert ''.join(d['buy'] for d in days if d['buy'] != '-') == order
    assert sum(total(days, k) for k in ('done','timeout','closing','full')) == 2737
    if not order or (busy and order == 'H'):
        continue
    parent = order[:-1]
    if size == 5 and 'H' not in parent:
        # Before hiring the fifth employee, use the corresponding four-person store.
        control = trials[match,assets,seed,4,parent]
    else:
        control = trials[match,assets,seed,size,parent]
    start = next(i for i,d in enumerate(days) if d['buy'] == order[-1])
    diffs = [d['cash']-c['cash'] for d,c in zip(days,control)]
    assert not any(diffs[:start])
    paid = next((i+1 for i,d in enumerate(diffs[start:]) if d >= 0),0)
    d = dict(match=match, assets=assets, seed=seed, size=size, order=order,
             purchases='|'.join(str(x['day']) for x in days if x['buy'] != '-'),
             buy=start+1, payback=paid, net30=diffs[29], net100=diffs[99], net365=diffs[-1],
             balance=days[-1]['cash'])
    for field in ['sales','wages','cost','done','timeout','closing','full','recovery']:
        d[field] = total(days,field)-total(control,field)
    assert d['net365'] == d['sales']-d['cost']
    d['calendar'] = round((days[-1]['cash']-2500)/(365+total(days,'recovery')) -
                          (control[-1]['cash']-2500)/(365+total(control,'recovery')),2)
    d['blocks'] = d['free'] = d['priced'] = 0
    if order.endswith('S'):
        for i in range(start,361,5):
            block = days[i:i+5]
            d['blocks'] += 1
            if total(block,'saved') >= 2 and total(block,'gain') > 0:
                d['free'] += int(total(block,'delta') > 0)
                d['priced'] += int(total(block,'delta') > 3100)
    rows.append(d)
    # Combined outlay, including the original waiting area, against no equipment.
    if order in ('HWC','WC','WHC'):
        baseline = trials[match,assets,seed,size,'H' if size == 5 else '']
        start = next(i for i,x in enumerate(days) if x['buy']=='W')
        diff = [x['cash']-y['cash'] for x,y in zip(days,baseline)]
        first_complete = next(j for j,x in enumerate(days) if x['buy']=='C')
        combo = d.copy()
        combo.update(order=order+'-base', buy=start+1, net30=diff[29], net100=diff[99], net365=diff[-1],
                     payback=next((i+1 for i,z in enumerate(diff[start:]) if i+start >= first_complete and z >= 0),0))
        for field in ['sales','wages','cost','done','timeout','closing','full','recovery']:
            combo[field] = total(days,field)-total(baseline,field)
        combo['calendar'] = round((days[-1]['cash']-2500)/(365+total(days,'recovery')) -
                                  (baseline[-1]['cash']-2500)/(365+total(baseline,'recovery')),2)
        rows.append(combo)
write('comparisons.csv', rows)
if busy and any(key[-1]=='HWCS' for key in trials):
    for key, series in trials.items():
        if key[-1] == 'HWCS':
            reverse = trials[key[:-1]+('HWSC',)]
            assert series[-1]['cash']-reverse[-1]['cash'] == (0 if reprice else -10)
            for a,b in zip(series,reverse):
                assert all(a[k]==b[k] for k in ('done','full','sales','wages','recovery'))
                assert a['timeout']+a['closing'] == b['timeout']+b['closing']
                assert a['timeout']==b['timeout'] or a['day']==4
    print('Checked both purchase orders across 18 scenarios')
# Hold the purchase date fixed. Cheaper alternatives never require extra cash.
prices = []
for r in rows:
    code = r['order'][-1]
    if code not in 'CSRO':
        continue
    for price,fee in {'C': [(1800,20 if reprice else 30),(1200,15),(900,0)],
                      'S': [(3000,20),(1500,5),(0,0)],
                      'R': [(800,5),(400,0)],'O': [(800,5),(400,0)]}[code]:
        base, daily = {'C':(1800,20 if reprice else 30),'S':(3000,20),'R':(800,5),'O':(800,5)}[code]
        saving = base-price+(366-r['buy'])*(daily-fee)
        prices.append({k:r[k] for k in ('match','assets','seed','size','order')} |
                      dict(price=price,fee=fee,net365=r['net365']+saving))
write('prices.csv',prices)

groups = defaultdict(list)
for r in rows:
    for a in ['All',r['assets']]:
        groups[r['match'],a,r['size'],r['order']].append(r)
summaries = []
for (match,assets,size,order), group in groups.items():
    assert len(group) == (9 if assets == 'All' else 3)
    s = dict(match=match,assets=assets,size=size,order=order)
    for k in ['net30','net100','net365','sales','wages','done','timeout','closing','full','recovery','calendar']:
        s[k] = round(mean(r[k] for r in group),1)
    s['positive'] = sum(r['net365']>0 for r in group)
    s['calendarPositive'] = sum(r['calendar']>0 for r in group)
    paid = [r['payback'] for r in group if r['payback']]
    s['paid'] = len(paid)
    s['median'] = median(paid) if paid else ''
    for k in ['blocks','free','priced']:
        s[k] = total(group,k)
    summaries.append(s)
write('summary.csv',summaries)
print('PASS',len(trials),'trials',len(rows),'comparisons')
