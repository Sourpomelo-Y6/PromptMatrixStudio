using System;
using System.Linq;
using PromptMatrixGame.Rules;

public static class DailyFinanceChecks
{
    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { checks++; return; }
        throw new Exception("Expected rejection");
    }

    private static ManualFloor Floor(uint seed, int close, params int[] arrivals) =>
        new ManualFloor(new[] { "staff" }, new[] { "guest" },
            (s, g, i, n) => new NormalPlaySessionV3(new[] { "A" }, i, true, n,
                (a, b, c) => true, (a, b, c, d) => new NormalPlayAsset("mock", "mock.png", "台詞", "描写")),
            seed, close: close, schedule: arrivals);

    private static void Tick(ManualFloor f)
    {
        Check(f.Advance(f.Revision, true), "advance " + f.Error);
    }

    private static void Serve(ManualFloor f, bool cancel)
    {
        var id = f.Queue.First().Id;
        Check(f.Seat(f.Revision, id, 1, "staff", "A"), "seat");
        if (!cancel)
        {
            Check(f.Reserve(f.Revision, id, NormalPlayRulesV2.Match), "reserve");
            Tick(f);
            Check(f.Read(f.Revision, id), "read");
        }
        Check(f.ConfirmEnd(f.Revision, id) && f.Settle(f.Revision, id) != null, "settle");
    }

    public static string Run()
    {
        checks = 0;
        var book = new DailyLedger();
        var first = Floor(book.NextSeed, 2);
        Reject(() => book.Open(Floor(3, 2)));
        book.Open(first);
        Reject(() => book.Open(Floor(2, 2)));
        Reject(() => book.Close(first));
        Tick(first);
        Tick(first);
        var a = book.Close(first);
        Check(a.Day == 1 && a.Seed == 2 && a.Opening == 1000 && a.Visits.Count == 0 &&
            a.Sales == 0 && a.Net == -300 && a.Closing == 700, "empty day");
        Check(book.Close(first) == a && book.History.Count == 1, "retry");

        var second = Floor(book.NextSeed, 3, 0, 0, 0, 1);
        book.Open(second);
        Reject(() => book.Close(first));
        Tick(second);
        Serve(second, true);
        Serve(second, false);
        Serve(second, false);
        Check(second.Finished && second.Sales > 0, "repeat");
        var last = second.Visits.Last();
        var id = last.Id;
        last.Id = second.Visits.First().Id;
        Reject(() => book.Close(second));
        last.Id = id;
        last.Status = VisitStatus.Waiting;
        Reject(() => book.Close(second));
        last.Status = VisitStatus.Cancelled;
        Reject(() => book.Close(second));
        last.Status = VisitStatus.Completed;
        Check(book.History.Count == 1 && book.Balance == 700, "unchanged after rejection");
        var b = book.Close(second);
        Check(b.Opening == a.Closing && b.Count(VisitStatus.Cancelled) == 1 &&
            b.Visits[0].Paid == 0 && b.Count(VisitStatus.Full) == 1 && b.Visits[2].Paid == null &&
            b.Count(VisitStatus.Completed) == 2 && b.Sales == second.Sales &&
            b.Visits.Select(v => v.Guest).Distinct().Count() == 1, "visit totals");
        last.Id = Guid.NewGuid();
        Check(b.Visits.Last().Id == id, "immutable snapshot");

        var third = Floor(book.NextSeed, 6, 0, 4, 4);
        book.Open(third);
        for (int i = 0; i < 5; i++) Tick(third);
        var v = third.Queue.First();
        Check(third.Seat(third.Revision, v.Id, 1, "staff", "A") &&
            third.Reserve(third.Revision, v.Id, NormalPlayRulesV2.Match), "late seat");
        Tick(third);
        Check(third.Closed && !third.Finished, "still occupied");
        Reject(() => book.Close(third));
        Check(third.Read(third.Revision, v.Id) && third.ConfirmEnd(third.Revision, v.Id) &&
            third.Settle(third.Revision, v.Id) != null, "after hours");
        var c = book.Close(third);
        Check(c.Day == 3 && c.Seed == 4 && c.Opening == b.Closing && c.Sales == third.Sales &&
            c.Count(VisitStatus.Closing) == 1 && c.Count(VisitStatus.Timeout) == 1, "departures");
        Check(book.TotalSales == second.Sales + third.Sales && book.TotalExpenses == 900 &&
            book.TotalNet == a.Net + b.Net + c.Net && book.Balance == 1000 + book.TotalNet, "period");

        var profit = new DailyLedger();
        var busy = new ManualFloor(new[] { "staff" }, new[] { "guest" },
            (s, g, i, n) => new NormalPlaySessionV3(new[] { "A" }, i, true, n,
                (a, b, c) => a == "A" && b == NormalPlayRulesV2.Match,
                (a, b, c, d) => new NormalPlayAsset("mock", "mock.png", "台詞", "描写")),
            profit.NextSeed, schedule: new[] { 0, 12 }, interactions: new[] { "A" });
        profit.Open(busy);
        Check(busy.ChangeMode(busy.Revision, ServiceMode.Automatic) && busy.Run(busy.Revision), "auto");
        for (int i = 0; i < 50 && !busy.Finished; i++) Check(busy.Pump(), "auto tick");
        var gain = profit.Close(busy);
        Check(gain.Net > 0 && gain.Sales == busy.Sales && gain.Closing == 700 + busy.Sales, "profit");
        var quiet = Floor(profit.NextSeed, 1);
        profit.Open(quiet);
        Tick(quiet);
        Check(profit.Close(quiet).Opening == gain.Closing, "positive carry");

        var red = new DailyLedger(200);
        foreach (long opening in new long[] { 200, -100 })
        {
            var f = Floor(red.NextSeed, 1);
            red.Open(f);
            Tick(f);
            Check(red.Close(f).Opening == opening && red.Balance == opening - 300, "negative carry");
        }
        return $"PASS {checks} checks. Sales={book.TotalSales} Expenses={book.TotalExpenses} Net={book.TotalNet} Balance={book.Balance} AutoSales={gain.Sales} AutoCarry={gain.Closing}";
    }
}
