using System;
using System.Linq;
using PromptMatrixGame.Rules;

public static class ManualFloorChecks
{
    private const string Match = NormalPlayRulesV2.Match;
    private static int checks;
    private static bool fail;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static NormalPlaySessionV3 Start(string staff, string guest, string initial, uint seed)
    {
        return new NormalPlaySessionV3(new[] { "A", "B" }, initial, true, seed,
            (i, a, r) => true, (i, a, r, n) => fail && staff == "2" ? null :
                new NormalPlayAsset(i + a + r + n, "mock.png", "台詞", "描写"));
    }

    private static ManualFloor Floor(int seats, int staff, int capacity = 2, int patience = 4,
        int[] schedule = null, int close = 6) =>
        new ManualFloor(Enumerable.Range(1, staff).Select(i => i.ToString()), new[] { "A", "B" },
            Start, 2, seats, close, capacity, patience, schedule ?? new[] { 0, 0, 1, 1, 2 });

    private static void Compare(int seats, int staff, string times, string full, string timeout,
        int capacity = 2, int patience = 4, int[] schedule = null)
    {
        var f = Floor(seats, staff, capacity, patience, schedule);
        int rounds = 0;
        while (!f.Finished)
        {
            Check(++rounds <= 10, "closing loop");
            while (f.CanSeat)
            {
                int free = Enumerable.Range(1, seats).First(i => f.Occupied.All(v => v.Seat != i));
                Check(f.Seat(f.Revision, f.Queue.First().Id, free, free.ToString(), "A"), "assign");
            }
            int before = f.Time;
            foreach (var v in f.Occupied)
                Check(f.Reserve(f.Revision, v.Id, Match), "reserve");
            Check(f.Advance(f.Revision) && f.Time == Math.Min(before + 1, 6), "clock");
            foreach (var v in f.Occupied.ToArray())
            {
                Check(f.Read(f.Revision, v.Id), "read");
                if (v.State.Turns == 4)
                {
                    Check(f.ConfirmEnd(f.Revision, v.Id), "manual end");
                    Check(f.Settle(f.Revision, v.Id) == v && v.Paid > 0, "checkout");
                }
            }
        }
        string Numbers(VisitStatus status) => string.Concat(f.Visits.Where(v => v.Status == status).Select(v => v.Number));
        string actual = string.Concat(f.Visits.Select(v => v.SeatedAt?.ToString() ?? "-"));
        Check(actual == times && Numbers(VisitStatus.Full) == full && Numbers(VisitStatus.Timeout) == timeout,
            $"seats={seats} staff={staff} times={actual}");
        Check(f.Completed == times.Count(char.IsDigit) && f.Visits.Count == 5 &&
            f.Sales == f.Visits.Sum(v => v.Score?.Fee ?? 0) && !f.Advance(f.Revision), "daily ledger");
        Console.WriteLine($"{seats}/{staff} seated={actual} full={full} timeout={timeout} completed={f.Completed} extra={rounds-6}");
    }

    private static void Intervention()
    {
        var f = Floor(2, 2, schedule: new[] { 0, 0, 4, 6 }, close: 8);
        Check(f.Advance(0) && !f.Advance(1), "assignment required");
        var a = f.Visits[0];
        var b = f.Visits[1];
        Check(f.Seat(f.Revision, b.Id, 2, "2", "A") && f.Time == 1, "pick second");
        Check(!f.Seat(f.Revision, a.Id, 1, "2", "A") && !f.Seat(f.Revision, a.Id, 2, "1", "A")
            && !f.Seat(f.Revision, a.Id, 1, "unknown", "A"), "exclusive");
        Check(f.Seat(f.Revision, a.Id, 1, "1", "A") && !f.Reserve(0, a.Id, Match), "stale");
        Check(!f.Reserve(f.Revision, a.Id, "B", true) && f.Reserve(f.Revision, a.Id, Match)
            && !f.Advance(f.Revision) && f.Reserve(f.Revision, a.Id, null) && a.Reservation == null, "withdraw");
        var single = Start("1", "A", "A", 2);
        while (f.Time <= 6)
        {
            bool change = f.Time == 2;
            Check(f.Reserve(f.Revision, a.Id, change ? "B" : Match, change)
                && f.Reserve(f.Revision, b.Id, Match), "choices");
            if (f.Time == 6)
            {
                var old = a.State;
                long revision = f.Revision;
                fail = true;
                Check(!f.Advance(revision) && f.Revision == revision && a.State == old && f.Time == 6 &&
                    f.Remaining(f.Queue.Single()) == 2 && f.Visits.Count == 3 && f.Error.Contains("席2"), "rollback");
                fail = false;
            }
            Check(f.Advance(f.Revision) && !f.Advance(f.Revision) && f.Error == null, "unread");
            Check(change ? single.TryChoose(single.Cursor) && single.TrySwitch(single.Cursor, "B")
                : single.TryPlay(single.Cursor, Match) == ActionBlockV2.None, "reference");
            Check(single.TryRead(single.Cursor) && single.State.Seed == a.State.Seed &&
                single.State.Stamina == a.State.Stamina && single.State.LastReaction == a.State.LastReaction &&
                single.History.Last().Kind == a.History.Last().Kind, "one seat parity");
            Check(f.Read(f.Revision, b.Id), "seat two read");
            if (f.Time < 7) Check(f.Read(f.Revision, a.Id), "seat one read");
        }
        Check(f.ConfirmEnd(f.Revision, b.Id) && f.Settle(f.Revision, a.Id) == null, "unread cannot bill");
        long r = f.Revision;
        Check(f.Settle(r, b.Id) == b && f.Settle(r, b.Id) == b && f.Revision == r + 1 &&
            f.Sales == b.Paid && f.Completed == 1 && a.Phase == PlayPhaseV3.Unread, "settle once");
        var c = f.Queue.First();
        Check(!f.CanSeat && !f.Seat(f.Revision, c.Id, 2, "2", "A") && f.Remaining(c) == 1 && f.Read(f.Revision, a.Id) && f.Time == 7, "last chance");
        Check(f.Seat(f.Revision, c.Id, 2, "2", "A") && c.State.Stamina == 17 &&
            c.Guest == a.Guest && a.Id != c.Id, "repeat guest and reset");
        Check(f.ConfirmEnd(f.Revision, c.Id) && f.Settle(f.Revision, c.Id).Paid == 0 &&
            f.Completed == 1 && c.Status == VisitStatus.Cancelled, "cancel");
        Check(single.TryConfirmEnd(single.Cursor) && single.TryEnd(single.Cursor) && f.ConfirmEnd(f.Revision, a.Id)
            && f.Settle(f.Revision, a.Id).Paid == single.Fee && f.Sales == single.Fee + b.Paid, "fee parity");
        Check(f.Advance(f.Revision, true) && f.Finished && f.Visits.Last().Status == VisitStatus.Closing, "close");
    }

    private static void StandardDay()
    {
        var f = new ManualFloor(new[] { "1", "2" }, new[] { "A", "B" }, Start, 2);
        Check(f.SeatCount == 2 && f.ClosingTime == 20 && f.Advance(0), "defaults");
        int natural = 0;
        while (!f.Finished)
        {
            while (f.CanSeat)
            {
                int free = f.Occupied.Any(v => v.Seat == 1) ? 2 : 1;
                Check(f.Seat(f.Revision, f.Queue.First().Id, free, free.ToString(), "A"), "standard seating");
            }
            var active = f.Occupied.ToArray();
            foreach (var v in active) Check(f.Reserve(f.Revision, v.Id, Match), "standard choice");
            Check(f.Advance(f.Revision), "standard tick");
            foreach (var v in active)
            {
                Check(f.Read(f.Revision, v.Id), "standard read");
                if (v.Phase != PlayPhaseV3.Finished) continue;
                Check(!f.Advance(f.Revision) && f.Settle(f.Revision, v.Id).Paid.HasValue, "natural settlement");
                if (v.State.Turns == 10) natural++;
            }
        }
        Check(f.Visits.Select(v => v.Arrival).SequenceEqual(new[] { 0, 0, 3, 5, 8, 10, 13, 16 })
            && natural > 0 && f.Time == 20 && f.Completed + f.Visits.Count(v =>
                v.Status == VisitStatus.Full || v.Status == VisitStatus.Timeout || v.Status == VisitStatus.Closing) == 8,
            "standard ledger");
        Console.WriteLine($"standard completed={f.Completed} limit={natural} sales={f.Sales}");
    }

    private static void Deadline()
    {
        var f = Floor(2, 2, schedule: new[] { 0, 1 }, close: 4);
        Check(f.Advance(0) && f.Remaining(f.Queue.Single()) == 3, "count arrival tick");
        Check(f.Advance(f.Revision, true) && !f.Advance(f.Revision), "defer once");
        Check(f.Advance(f.Revision, true) && f.Remaining(f.Queue.First()) == 1, "deadline");
        Check(f.Advance(f.Revision, true) && f.Finished && f.Visits[0].Status == VisitStatus.Timeout &&
            f.Visits[1].Status == VisitStatus.Closing && f.Sales == 0, "timeout precedes close");
    }

    public static void Run()
    {
        checks = 0;
        Compare(2, 1, "1----", "45", "23");
        Compare(2, 2, "11---", "5", "34");
        Compare(4, 2, "11---", "5", "34");
        Compare(4, 4, "11225", "", "");
        Compare(2, 2, "1155-", "5", "", patience: 5);
        Compare(2, 2, "11--5", "", "34", capacity: 3);
        Compare(2, 2, "1155-", "5", "", schedule: new[] { 0, 0, 2, 2, 4 });
        Intervention();
        StandardDay();
        Deadline();
        Console.WriteLine($"ManualFloor passed {checks} checks");
    }
}
