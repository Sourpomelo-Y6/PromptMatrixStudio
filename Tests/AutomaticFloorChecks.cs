using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class AutomaticFloorChecks
{
    private static string root;
    private static int checks;
    private static Action duringLoad;
    private static string failedStaff;
    private const string Match = NormalPlayRulesV2.Match;
    private const string Direct = NormalPlayRulesV2.Direct;

    private static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++;
    }

    private static FloorStorage Store(string slot) => new FloorStorage(Path.Combine(root, slot), new string('b', 64));

    private static ManualFloor Open(string slot, ServiceMode mode = ServiceMode.Automatic, int seats = 4)
    {
        var f = new ManualFloor(new[] { "d", "b", "c", "a" }, new[] { "guest", "other" },
            (staff, guest, initial, seed) => new NormalPlaySessionV3(new[] { "missing", "A" }, initial, true, seed,
                (i, a, r) => i == "A" && a == Match, (i, a, r, n) =>
                {
                    var hook = duringLoad;
                    duringLoad = null;
                    hook?.Invoke();
                    return staff == failedStaff ? null : new NormalPlayAsset(staff + r + n, "mock", "台詞", "描写");
                }), 2, seats, 11, 4, 4, new[] { 0, 0, 0, 0, 8 },
            new[] { "missing", "A" }, (staff, guest) => guest == "guest" && (staff == "c" || staff == "d"));
        if (slot != null) f.Attach(Store(slot), true);
        if (f.Generation == 0 && mode != ServiceMode.Manual)
            Check(f.ChangeMode(f.Revision, mode), "initial mode");
        return f;
    }

    private static ManualFloor Day(string slot, bool restart)
    {
        var f = Open(slot);
        Check(f.Run(f.Revision) && f.Pump() && f.Queue.Count() == 4 && !f.Occupied.Any(), "arrival only");
        Check(!f.Seat(f.Revision, f.Queue.First().Id, 1, "a", "A"), "automatic seating only");
        while (!f.Finished)
        {
            if (restart)
            {
                int generation = f.Generation;
                f = Open(slot, ServiceMode.Manual, 2);
                Check(f.Generation == generation && !f.Running && f.SeatCount == 4 &&
                    f.Mode == ServiceMode.Automatic && f.Run(f.Revision), "stopped on load");
            }
            Check(f.Pump(), "one tick " + f.Error);
            if (f.Time == 2)
            {
                Check(string.Concat(f.Occupied.Select(v => v.Employee)) == "cadb", "affinity then ordinal ID");
                Check(f.Occupied.All(v => v.State.Turns == 1 && v.History[0].From == "A" &&
                    v.History[0].Action.ActionId == Match && v.Phase == PlayPhaseV3.Ready), "automatic read");
            }
            if (f.Time == 10) Check(f.Queue.Count() == 1 && f.Remaining(f.Queue.First()) == 2, "wait");
            Check(f.Time <= 11 && f.Generation <= 12, "one generation per step");
        }
        Check(!f.Running && f.Completed == 4 && f.Visits.Last().Status == VisitStatus.Closing &&
            f.Sales == 2700 && f.Visits.Take(4).All(v => v.State.Turns == 10), "simultaneous checkout");
        f = Open(slot);
        var old = f.Generation;
        foreach (var v in f.Visits.Take(4)) Check(f.Settle(0, v.Id) == v, "idempotent");
        Check(f.Finished && f.Generation == old && f.Sales == 2700 && !f.Run(f.Revision), "end of day");
        return f;
    }

    private static void Semi()
    {
        var f = Open("semi", ServiceMode.SemiAutomatic, 2);
        Check(f.Run(f.Revision) && f.Pump() && !f.Running && !f.Advance(f.Revision), "pause for assignment");
        var a = f.Visits[1];
        var b = f.Visits[0];
        Check(f.Seat(f.Revision, a.Id, 2, "d", "A") && !f.Seat(f.Revision, b.Id, 1, "d", "A") &&
            f.Seat(f.Revision, b.Id, 1, "a", "A") && f.Time == 1, "choose partners");
        Check(!f.Reserve(f.Revision, a.Id, Match) && !f.ConfirmEnd(f.Revision, a.Id), "automatic ownership");
        Check(f.Run(f.Revision) && f.Pump() && f.Running, "semi step");
        f.Pause();
        Check(!f.Pump() && f.Time == 2, "manual pause");
        Check(f.Run(f.Revision), "continue");
        duringLoad = () => Check(f.Intervene(f.Revision, a.Id), "request while advancing");
        Check(f.Pump() && !f.Running && a.Intervening && a.State.Turns == 2 && b.State.Turns == 2, "stop on boundary");
        int wait = f.Remaining(f.Queue.First());
        Check(!f.Advance(f.Revision) && !f.Run(f.Revision) && f.Remaining(f.Queue.First()) == wait, "freeze");
        Check(f.Reserve(f.Revision, a.Id, Match) && !f.ChangeMode(f.Revision, ServiceMode.Automatic) &&
            !f.Intervene(f.Revision, a.Id, false), "keep reservation");
        f = Open("semi");
        Check(f.Mode == ServiceMode.SemiAutomatic && f.SeatCount == 2 && !f.Running &&
            f.Visits[1].Intervening && f.Visits[1].Reservation == null, "restore override");
        Check(f.Reserve(f.Revision, a.Id, Match) && f.Advance(f.Revision), "mixed tick");
        f = Open("semi");
        Check(f.Visits[1].Phase == PlayPhaseV3.Unread && f.Visits[0].Phase == PlayPhaseV3.Ready &&
            !f.ChangeMode(f.Revision, ServiceMode.Automatic) && !f.Intervene(f.Revision, a.Id, false), "unread retained");
        Check(f.Read(f.Revision, a.Id) && f.Intervene(f.Revision, a.Id, false), "hand back");
        f = Open("semi");
        Check(!f.Visits[1].Intervening && f.ChangeMode(f.Revision, ServiceMode.Automatic) &&
            f.Visits[1].Employee == "d" && f.Advance(f.Revision) && f.Visits[1].Phase == PlayPhaseV3.Ready, "resume auto");
        Check(f.ChangeMode(f.Revision, ServiceMode.Manual) && !f.Run(f.Revision) &&
            !f.Advance(f.Revision), "all manual");
        Check(Open("semi").Mode == ServiceMode.Manual, "mode persisted");
    }

    private static void PartialPayment()
    {
        var f = Open("partial");
        while (f.Time < 10) Check(f.Advance(f.Revision), "prepare final hand");
        var a = f.Visits[0];
        var b = f.Visits[1];
        Check(f.Intervene(f.Revision, a.Id) && f.Reserve(f.Revision, a.Id, Match) &&
            f.Advance(f.Revision) && f.Closed && !f.Finished, "closing intervention");
        f = Open("partial");
        int paid = f.Sales;
        Check(f.Completed == 3 && f.Occupied.Single().Id == a.Id && f.Visits[0].Phase == PlayPhaseV3.Unread &&
            f.Settle(0, b.Id).Paid > 0 && f.Sales == paid && f.Read(f.Revision, a.Id), "three paid");
        f = Open("partial");
        Check(!f.Intervene(f.Revision, a.Id, false) && !f.ChangeMode(f.Revision, ServiceMode.Manual) &&
            f.Sales == paid && f.Settle(f.Revision, a.Id).Paid == 2700 - paid, "pending manual payment");
        f = Open("partial");
        Check(f.Finished && f.Sales == 2700 && f.Completed == 4 && !f.Visits[0].Intervening, "all paid");
    }

    private static void Failure(string slot)
    {
        var f = Open(slot);
        Check(f.Advance(f.Revision), "first");
        failedStaff = "b";
        Check(f.Run(f.Revision) && !f.Pump() && !f.Running && f.Error.Contains("席4") &&
            f.Time == 1 && f.Queue.Count() == 4 && !f.Occupied.Any(), "rollback seat assignment");
        failedStaff = null;
        if (slot != null) f = Open(slot);
        while (f.Time < 10) Check(f.Advance(f.Revision), "until final");
        if (slot == null) return;
        var generation = f.Generation;
        using (File.Open(Store(slot).PathName + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(!f.Advance(f.Revision) && f.Generation == generation && f.Sales == 0 &&
                f.Occupied.All(v => v.State.Turns == 9), "all payments rolled back");
        f = Open(slot);
        Check(f.Advance(f.Revision) && f.Sales == 2700 && Open(slot).Completed == 4, "retry all payments");
    }

    private static void Policy()
    {
        bool switched = false, recovered = false;
        for (uint seed = 1; seed < 5000 && !(switched && recovered); seed++)
        {
            var f = new ManualFloor(new[] { "a" }, new[] { "g" },
                (e, g, i, s) => new NormalPlaySessionV3(new[] { "A", "B" }, i, false, s,
                    (x, a, r) => true, (x, a, r, n) => new NormalPlayAsset("id","mock","台詞","描写")),
                seed, schedule: new[] { 0 }, interactions: new[] { "A", "B" });
            if (!f.ChangeMode(0, ServiceMode.Automatic) || !f.Advance(f.Revision) || !f.Advance(f.Revision))
                throw new Exception("policy start");
            var v = f.Visits[0];
            string previous = v.State.LastReaction;
            if (previous != "confused" && previous != "refuse") continue;
            if ((previous == "confused" && switched) || (previous == "refuse" && recovered)) continue;
            Check(v.History[0].Action.ActionId == Direct && f.Advance(f.Revision), "direct");
            if (previous == "confused")
            {
                Check(v.History.Last().Kind == EntryKindV3.Switch && v.History.Last().To == "B", "switch");
                switched = true;
            }
            else
            {
                Check(v.History.Last().Action.ActionId == Match, "recovery");
                recovered = true;
            }
        }
        Check(switched && recovered, "policy coverage");
    }

    private static void ShortStaff()
    {
        bool available = false;
        var f = new ManualFloor(new[] { "a" }, new[] { "guest" },
            (e, g, i, seed) => new NormalPlaySessionV3(new[] { "A" }, i, true, seed,
                (x, a, r) => available, (x, a, r, n) => new NormalPlayAsset("id", "mock", "台詞", "描写")),
            2, seats: 4, schedule: new[] { 0, 0 }, interactions: new[] { "A" });
        Check(f.ChangeMode(0, ServiceMode.Automatic) && f.Run(f.Revision) && f.Pump(), "short staff");
        Check(!f.Pump() && !f.Running && f.Error != null && f.Time == 1 && f.Queue.Count() == 2, "no start");
        available = true;
        Check(f.Advance(f.Revision) && f.Occupied.Count() == 1 && f.Queue.Count() == 1, "no shared staff");
        available = false;
        Check(!f.Advance(f.Revision) && f.Time == 2 && f.Occupied.Single().State.Turns == 1 &&
            f.Remaining(f.Queue.Single()) == 2 && f.Error.Contains("席1"), "no legal action");
        available = true;
        Check(f.Advance(f.Revision) && f.Advance(f.Revision) && f.Visits[1].Status == VisitStatus.Timeout,
            "patience still expires with one employee");
    }

    public static void Run(string path)
    {
        root = path;
        checks = 0;
        var x = Day("continuous", false);
        var y = Day("reload", true);
        for (int i = 0; i < 4; i++)
        {
            var a = x.Visits[i];
            var b = y.Visits[i];
            Check(a.Paid == b.Paid && a.State.Seed == b.State.Seed &&
                a.History.Select(h => h.Action.Asset.CandidateId).SequenceEqual(b.History.Select(h => h.Action.Asset.CandidateId)),
                "same history");
        }
        Semi();
        PartialPayment();
        Failure(null);
        Failure("fault");
        Policy();
        ShortStaff();
        Console.WriteLine($"Automatic service passed {checks} checks, generation={x.Generation}, sales={x.Sales}");
    }
}
