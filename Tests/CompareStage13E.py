"""Compare actual daily ledgers with the Stage 13-C comfort20 fixed-date estimate."""
import csv
import sys
from collections import Counter, defaultdict
from pathlib import Path

root = (Path(__file__).resolve().parents[1] / 'TestResults').resolve()


def read(name, stage):
    folder = (root / name).resolve()
    if folder.parent != root or not folder.name.startswith(stage + '-'):
        raise ValueError(name)
    with (folder / 'days.csv').open(encoding='utf-8-sig', newline='') as f:
        yield from csv.DictReader(f)


def key(row):
    return row['seed'], row['assets'], row['size'], row['order']


def main(actual, base, busy, combined):
    trials = defaultdict(list)
    for r in read(actual, '13E'):
        trials[key(r)].append(r)
    assert len(trials) == 153 and all(len(days) == 365 for days in trials.values())
    sources = {'HS': busy, 'HWCS': combined, 'HWSC': combined}
    matched = Counter()
    savings = Counter()
    for source in [base, busy, combined]:
        for r in read(source, '13C'):
            k = key(r)
            if r['match'] != 'False' or k not in trials or sources.get(r['order'], base) != source:
                continue
            d = trials[k][matched[k]]
            matched[k] += 1
            if r['buy'] == 'C' or savings[k]:
                savings[k] += 10
                r['cost'] = str(int(r['cost']) - 10)
            r['cash'] = str(int(r['cash']) + savings[k])
            for field, value in d.items():
                assert value == r[field], (k, d['day'], field, value, r[field])
    assert len(matched) == 144 and set(matched.values()) == {365}
    print('PASS 144 scenarios, 52560 days matched')
    deltas = []
    for k, days in trials.items():
        if k[-1] != 'HWSCR':
            continue
        other = trials[k[:-1]+('HWSC',)]
        assert sum(int(d['done'])+int(d['closing'])+int(d['full'])+int(d['timeout']) for d in days) == 2737
        deltas.append(int(days[-1]['cash'])-int(other[-1]['cash']))
    assert len(deltas) == 9
    print('All equipment vs no rest room: min, mean, max', min(deltas), sum(deltas)/9, max(deltas))


if __name__ == '__main__':
    if not __debug__:
        raise RuntimeError('Assertions required')
    main(*sys.argv[1:])
