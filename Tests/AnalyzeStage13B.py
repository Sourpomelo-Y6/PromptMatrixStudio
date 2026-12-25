import csv
import sys
from collections import Counter, defaultdict
from pathlib import Path

if not __debug__:
    raise RuntimeError("Run without -O")
root = Path(__file__).resolve().parents[1] / "TestResults"
run = root / sys.argv[1]
if run.resolve().parent != root.resolve() or not run.name.startswith("13B-"):
    raise ValueError("Expected a 13B run name")


def read(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        yield from csv.DictReader(stream)


def total(rows, key):
    return sum(int(r[key] or 0) for r in rows)


def done(r):
    return r["Status"] == "Completed"


def compare(rows, reference, fields):
    for a, b in zip(rows, reference, strict=True):
        for key in fields:
            assert a[key] == b[key], (key, a[key], b[key])


annual = [r for r in read(run / "days.csv") if r["Assets"] == "Year"]
balances = list(read(run / "balance.csv"))
assert len(annual) == 365 and len(balances) == 37
if len(sys.argv) == 4:
    for name in sys.argv[2:]:
        assert (root / name).resolve().parent == root.resolve() and name.startswith("12I-")
    compare(annual, read(root / sys.argv[2] / "year.csv"),
            "Day Sales Balance Done Timeout Full Closing Off".split())
    compare(balances[:-1], read(root / sys.argv[3] / "balance.csv"),
            list(balances[0])[:13])
    print("Matched 365 days and 36 scenarios")
for r in balances:
    assert int(r["Balance"]) == 2500 + int(r["Sales"]) - sum(
        int(r[k]) for k in ("Wages", "Retainers", "Hiring", "Other"))
for size in "1245":
    for asset in ("Standard", "Single", "MatchOnly"):
        rows = [r for r in balances if r["Target"] == size and r["Assets"] == asset]
        assert len(rows) == 3
        print(size, asset, "recovery", [r["Recovery"] for r in rows], "net/calendar day",
              round(sum((int(r["Balance"])-2500)/(365+int(r["Recovery"])) for r in rows)/3, 1))
        if size == "5":
            print("totals", {k: total(rows, k) for k in "Sales Wages Retainers Hiring Other Balance Fatigue".split()})

cases = defaultdict(list)
for r in read(run / "visits.csv"):
    assert int(r["Reasons"]) == sum(bit for c, bit in zip("SEI", (1, 2, 4)) if c in r["Trace"])
    cases[r["Case"]].append(r)
assert len(cases) == 14
for name, rows in cases.items():
    paid = [r for r in rows if done(r)]
    print(name, Counter(r["Status"] for r in rows), "sales", total(rows, "Paid"))
    if name in ("Year", "Standard", "Full4"):
        print("timeouts", Counter(r["Trace"] for r in rows if r["Status"] == "Timeout"))
    if name in ("Standard", "Single", "MatchOnly", "FixedMatch", "FixedSingle", "NoSwitch", "PreferMatch", "Both"):
        assert len(rows) == 8211
        if name in ("Standard", "Single", "MatchOnly"):
            group = [r for r in balances if r["Assets"] == name and r["Target"] == "5"]
            assert total(rows, "Paid") == total(group, "Sales") and len(paid) == total(group, "Done")
        steps = total(paid, "Steps")
        print("fee, steps, sales/step, regular", round(total(paid,"Paid")/len(paid),2),
              round(steps/len(paid),3), round(total(paid,"Paid")/steps,2), total(rows,"Regular"))
        print({k: round(total(paid,k)/len(paid),2) for k in
               "Score Affinity Intimacy Excitement Reactions Special Burden Ending".split()})
        print(Counter(r["End"] for r in paid), Counter(r["Base"] for r in paid),
              "discount", total(paid,"Base")-total(paid,"Paid"))
        print(Counter(a for r in paid for a in r["Actions"].split("|")))
        for guest in sorted(set(r["Guest"] for r in rows)):
            g = [r for r in paid if r["Guest"] == guest]
            print(guest, len(g), total(g,"Paid"), total(g,"Steps"))

for base, alt in (("Year","Seat5"), ("Year","QueuePlus"), ("Year","Patience5"),
                  ("Full4","Full5"), ("Standard","NoSwitch"), ("Standard","PreferMatch"), ("Standard","Both"), ("Standard","FixedSingle"), ("Standard","FixedMatch")):
    a, b = cases[base], cases[alt]
    compare(a, b, "Seed Day Number Guest Arrival FullDay".split())
    gained = [x for x,y in zip(a,b) if not done(x) and done(y)]
    lost = [x for x,y in zip(a,b) if done(x) and not done(y)]
    print(base, alt, "gained/lost/delta", len(gained),len(lost),total(b,"Paid")-total(a,"Paid"),
          Counter(x["Trace"] for x in gained))
    if alt in ("Seat5","QueuePlus"):
        compare(a,b,[k for k in a[0] if k not in ("Case", "Reasons", "Trace")])

for left, right in (("Both", "FixedMatch"), ("NoSwitch", "FixedSingle")):
    compare(cases[left], cases[right], [k for k in cases[left][0] if k != "Case"])
    print("Matched visit details", left, right)

previous = {}
for r in read(run / "days.csv"):
    key = r["Seed"], r["Assets"], r["Target"]
    assert int(r["Recovery"]) == int(previous.get(key) == "100")
    previous[key] = r["Min"]
print("All recovery days match previous fatigue limits")
