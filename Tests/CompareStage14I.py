"""Check Stage 14-I local Debug runs against each other and the Stage 13-I baseline."""
import csv
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "TestResults"
POLICIES = ("Standard", "Turnover", "UnitPrice")


def run(name, prefix, length=32):
    if not re.fullmatch(prefix + r"-[0-9a-f]{%d}" % length, name):
        raise ValueError(name)
    return ROOT / name


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def check_old(regression, balance):
    stages = ("8C 8D 8E 9C 9D 9E 10C 10D 10E 10F 10H 11C 11D 11E 11F "
              "11HBalance 12B 12C 12D 12E 12F 12G").split()
    lines = (regression / "results.txt").read_text(encoding="utf-8-sig").splitlines()
    assert lines == ["PASS " + stage for stage in stages]
    for stage in stages:
        log = (regression / (stage + ".log")).read_text(encoding="utf-8-sig")
        assert re.search(r"\bpass(?:ed)?\b", log, re.I) and "exception:" not in log.lower(), stage
    old = rows(ROOT / "12I-balance-89a8b8214bae41b1adc23128773d6109/balance.csv")
    new = rows(balance / "balance.csv")
    assert len(new) == 36 and new == old
    assert len({(r["Seed"], r["Assets"], r["Target"]) for r in new}) == 36
    assert all(r["Days"] == "365" and r["BlockedDay"] == "0" and
               r["FinalStaff"] == r["Target"] for r in new)
    print("PASS 22 regressions, 36 legacy scenarios identical")


def check_year(daily, player):
    year = rows(daily / "year.csv")
    full = rows(player / "year.csv")
    assert len(year) == 365 and len(full) == 1000
    cash, generation, visits = 2500, 1, 0
    for day, r in enumerate(full, 1):
        if day <= 365:
            assert year[day-1] == r, ("restart", day)
        assert int(r["Day"]) == day and r["Detail"], day
        assert r["Policy"] == POLICIES[(day-1) % 3], day
        assert int(r["Generation"]) > generation, day
        generation = int(r["Generation"])
        visits += int(r["Visits"])
        assert int(r["Visits"]) == sum(int(r[k]) for k in ("Done", "Timeout", "Full", "Closing")), day
        assert int(r["Purchase"]) == {2: 500, 10: 1800, 15: 3000, 20: 800}.get(day, 0), day
        assert int(r["Maintenance"]) == sum(cost for start, cost in
            ((2, 50), (10, 20), (15, 20), (20, 5)) if day >= start), day
        assert int(r["Hiring"]) == (3000 if day == 3 else 0), day
        assert int(r["Retainers"]) == (120 if day < 3 else 150), day
        net = int(r["Sales"]) - 300 - sum(int(r[k]) for k in
              ("Wages", "Retainers", "Hiring", "Purchase", "Maintenance"))
        cash += net
        assert net == int(r["Net"]) and cash == int(r["Balance"]), day
        if day in (30, 100, 365, 1000):
            totals = [sum(int(x[k]) for x in full[:day]) for k in
                      ("Done", "Timeout", "Full", "Closing", "Sales")]
            print(day, visits, *totals, cash, generation)
        if day == 365:
            assert visits == 2737
            report = (daily / "result.txt").read_text(encoding="utf-8-sig")
            assert report == (f"PASS days=365 visits={visits} balance={cash} "
                              f"diskOperations={generation-1} generation={generation}")
    report = (player / "result.txt").read_text(encoding="utf-8-sig")
    assert re.fullmatch(f"PASS days=1000 visits={visits} balance={cash} "
                        rf"diskOperations=([0-9]+) generation={generation}", report)
    timings = rows(player / "timings.csv")
    assert len(timings) == 16
    for day in (30, 100, 365, 1000):
        samples = [r for r in timings if int(r["Day"]) == day]
        assert {r["Operation"] for r in samples} == {"Reload", "AdvanceSave", "Analysis", "SwitchUI"}
        assert all(int(r["Bytes"]) > 0 and float(r["MaxMs"]) >= float(r["MedianMs"]) > 0
                   for r in samples)
    print("PASS 365 days identical, 1000 days reconciled")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    daily, player, regression, balance = sys.argv[1:]
    check_old(run(regression, "12I-regression"), run(balance, "12I-balance"))
    check_year(run(daily, "14I-year"), run(player, "14IP", 12))
