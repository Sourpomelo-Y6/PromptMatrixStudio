"""Cross-check the Stage 15-I Player, morning reloads and independent growth totals."""
from bisect import bisect_right
from collections import Counter
from itertools import groupby
import sys
from CompareStage14I import check_old, check_year, rows, run

SKILLS = ("Service", "Speed", "Stamina")
POLICIES = ("Balanced",) + SKILLS
STAFF = ("staff", "staff2", "staff3", "staff4", "staff5")
# Total cost of n increments from level 20, in hundredths of hundredths of XP.
COSTS = [5000 * n * (19 + n) for n in range(81)]


def check_growth(daily, player):
    first = rows(daily / "training.csv")
    full = rows(player / "training.csv")
    assert len(first) == 365 * 5 - 2 and len(full) == 1000 * 5 - 2
    for left, right in zip(first, full):
        assert left == right, ("training reload", left, right)
    ledger = rows(player / "year.csv")
    points, work = Counter(), Counter()
    focus = dict.fromkeys(STAFF, "Balanced")
    caps = {}
    through = 0
    for day, group in groupby(full, key=lambda r: int(r["Day"])):
        assert day == through + 1
        through = day
        staff = STAFF[:4] if day < 3 else STAFF
        i = (day - 1) % len(staff)
        focus[staff[i]] = POLICIES[((day - 1) // 30 + i) % 4]
        team = list(group)
        assert [r["Employee"] for r in team] == list(staff)
        summary = ledger[day - 1]
        assert sum(int(r["Completed"]) for r in team) == int(summary["Done"])
        assert sum(r["Shift"] == "Off" for r in team) == int(summary["Off"])
        assert sum(int(r["Fatigue"]) == 100 for r in team) == int(summary["Caps"])
        for index, r in enumerate(team):
            emp = r["Employee"]
            talent = (SKILLS + ("Generalist",))[index % 4]
            assert r["Talent"] == talent and r["Policy"] == focus[emp], (day, emp)
            assert 0 <= int(r["Credit"]) < 800 and 0 <= int(r["Fatigue"]) <= 100
            base = {"Off": 0, "Early": 5, "Late": 5, "FullDay": 8}[r["Shift"]]
            assigned, done = int(r["Assigned"]), int(r["Completed"])
            assert 0 <= done <= assigned and (base or not assigned)
            xp = min(20, base + assigned + 2 * done)
            work[emp] += int(base > 0)
            for skill in SKILLS:
                share = (34 if skill == "Service" else 33) if focus[emp] == "Balanced" else (
                    60 if focus[emp] == skill else 20)
                bonus = 108 if talent == "Generalist" else 125 if talent == skill else 100
                points[emp, skill] += xp * share * bonus
                total = points[emp, skill]
                gain = bisect_right(COSTS, total) - 1
                remainder = total - COSTS[gain] if gain < 80 else 0
                assert (int(r[skill]), int(r[skill+"XP"])) == (20+gain, remainder), (day, emp, skill)
                if gain == 80:
                    caps.setdefault((emp, skill), day)
        if day in (7, 30, 100, 365, 1000):
            print(day, "levels", ["/".join(r[k] for k in SKILLS) for r in team], "caps", len(caps))
    assert through == 1000
    print("first cap days", caps, "worked", dict(work))
    print("PASS 1823 staff-days identical, 4998 staff-days independently checked")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    year, continuous, regression, balance = sys.argv[1:]
    daily, player = run(year, "15I-year"), run(continuous, "15IP", 12)
    check_old(run(regression, "12I-regression"), run(balance, "12I-balance"))
    check_year(daily, player)
    check_growth(daily, player)
