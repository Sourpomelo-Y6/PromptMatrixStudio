"""Reconcile morning reloads with the Debug Player and independently rebuild nominations."""
from collections import Counter, defaultdict
import sys
from CompareStage15I import STAFF, check_growth, check_old, check_year, rows, run

GUESTS = ("match", "other", "third", "fourth")


def check_pairs(daily, player):
    first = rows(daily / "pairs.csv")
    full = rows(player / "pairs.csv")
    assert len(first) == 7300 and len(full) == 20000
    assert first == full[:len(first)], "pair history changed across morning reloads"
    reconcile(player, full)
    print("PASS 7300 pair-days identical, 20000 pair-days reconciled")


def reconcile(player, full):
    history = defaultdict(list)
    regular = Counter()
    picks = {}
    acquired = {}
    completed, requests = Counter(), Counter()
    changes = met = 0
    hires = rows(player / "training.csv")
    by_employee = {(int(r["Day"]), r["Employee"]): int(r["Completed"]) for r in hires}
    ledger = rows(player / "year.csv")
    assert len(full) == len(ledger)*20
    for day, summary in enumerate(ledger, 1):
        block = full[(day-1)*20:day*20]
        assert [(int(r["Day"]), r["Guest"], r["Employee"]) for r in block] == [
            (day, g, s) for g in GUESTS for s in STAFF]
        assert sum(int(r["Sales"]) for r in block) == int(summary["Sales"])
        assert sum(int(r["Done"]) for r in block) == int(summary["Done"])
        for s in STAFF:
            total = sum(int(r["Done"]) for r in block if r["Employee"] == s)
            assert total == by_employee.get((day, s), 0)
            completed[s] += total
        for i, guest in enumerate(GUESTS):
            group = block[i*5:i*5+5]
            current = picks.get(guest, "")
            scores, last = {}, {}
            good = False
            for r in group:
                emp = r["Employee"]
                assert r["Preferred"] == current
                count = int(r["Done"])
                assert 0 <= int(r["Satisfied"]) <= count
                if current:
                    requests[current] += count
                    if current == emp:
                        met += count
                days = history[guest, emp]
                if int(r["Satisfied"]):
                    days.append(day)
                    good = True
                recent = sum(d > day-30 for d in days[-30:])
                assert (len(days), recent, days[-1] if days else 0) == tuple(
                    int(r[k]) for k in ("Days", "Recent", "Last")), (day, guest, emp)
                if days:
                    scores[emp] = min(10, len(days)) + 2*recent
                    last[emp] = days[-1]
            regular[guest] += good
            if regular[guest] >= 3:
                best = min(scores, key=lambda e: (-scores[e], -last[e], e))
                if not current or scores[best] >= scores[current]+4:
                    picks[guest] = best
                    changes += bool(current)
                    acquired.setdefault(best, day)
            assert all(r["Next"] == picks.get(guest, "") for r in group), (day, guest)
        if day in (30, 100, 365, 1000):
            print(day, "completed", dict(completed), "requests", dict(requests),
                  "met", met, "changes", changes, "first earned at close", acquired)
            print("top completed %.2f%%, top requested %.2f%%, met %.2f%%" % (
                100*max(completed.values())/sum(completed.values()),
                100*max(requests.values())/sum(requests.values()), 100*met/sum(requests.values())))
    assert changes and met and met < sum(requests.values())


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    year, continuous, regression, balance = sys.argv[1:]
    daily, player = run(year, "16I-year"), run(continuous, "16IP", 12)
    check_old(run(regression, "12I-regression"), run(balance, "12I-balance"))
    check_year(daily, player)
    check_growth(daily, player)
    check_pairs(daily, player)
