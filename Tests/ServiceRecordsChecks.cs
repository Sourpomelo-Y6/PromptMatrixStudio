using System;
using System.Linq;
using PromptMatrixGame.Rules;

public static class ServiceRecordsChecks
{
    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static readonly string[] Staff = { "staff", "staff2", "staff3", "staff4" };
    private static readonly string[] Guests = { "match", "other" };
    private static readonly string[] Interactions = { "A", "B", "C", "D" };

    internal static ManualFloor Floor(uint seed, int capacity, int[] schedule = null) =>
        new ManualFloor(Staff, Guests, (s, g, i, n) =>
            new NormalPlaySessionV3(Interactions, i, g == "match", n,
                (id, a, r) => id == "A" || id == "B" ||
                    (id == "C" && (a == NormalPlayRulesV2.Match || a == NormalPlayRulesV2.Direct)),
                (a, b, c, d) => new NormalPlayAsset($"{a}-{b}-{c}-{d % 3 + 1}", "mock.png", "台詞", "描写")),
            seed, seats: 4, capacity: capacity, schedule: schedule,
            interactions: Interactions, affinity: (s, g) => g == "match");

    private static void ManualCases()
    {
        var book = new DailyLedger();
        var floor = Floor(book.NextSeed, 2, new[] { 0, 0, 0, 19 });
        book.Open(floor);
        Check(floor.Advance(floor.Revision), "arrivals");
        var id = floor.Queue.Last().Id;
        Check(floor.Seat(floor.Revision, id, 1, "staff2", "B") &&
            floor.ConfirmEnd(floor.Revision, id) && floor.Settle(floor.Revision, id) != null, "cancel");
        id = floor.Queue.First().Id;
        Check(floor.Seat(floor.Revision, id, 1, "staff", "B"), "start B");
        foreach (var choice in new[] { NormalPlayRulesV2.Match, "A", NormalPlayRulesV2.Match })
            Check(floor.Reserve(floor.Revision, id, choice, choice == "A") &&
                floor.Advance(floor.Revision) && floor.Read(floor.Revision, id), "play " + choice);
        Check(floor.ConfirmEnd(floor.Revision, id) && floor.Settle(floor.Revision, id) != null, "settle");
        while (!floor.Finished) Check(floor.Advance(floor.Revision, true), "close");
        try
        {
            book.Close(floor, _ => throw new System.IO.IOException("mock"));
            throw new Exception("persist should fail");
        }
        catch (System.IO.IOException) { Check(book.History.Count == 0, "no premature posting"); }
        var day = book.Close(floor);
        var first = day.Visits[0];
        Check(first.MainInteraction == "B" && first.Actions.SequenceEqual(new[] { ("B", 1), ("A", 1) }),
            "earliest action wins tie");
        Check(day.Visits[1].Status == VisitStatus.Cancelled && day.Visits[1].Employee == "staff2" &&
            day.Visits[1].Satisfaction == null && day.Visits[1].Actions.Count == 0, "cancel receipt");
        Check(day.Count(VisitStatus.Full) == 1 && day.Count(VisitStatus.Closing) == 1, "departures");
        floor.Visits[0].Employee = "changed";
        var stats = new ServiceRecords(book.History, 1);
        Check(stats.Pairs.Count == 1 && stats.Pairs[("staff", "match")].Completed == 1 &&
            stats.Guests.Count == 1 && stats.Employees.Count == 1, "posted snapshot only");
    }

    public static string Run()
    {
        checks = 0;
        ManualCases();
        var book = new DailyLedger();
        bool switched = false;
        for (int day = 1; day <= 4; day++)
        {
            var floor = Floor(book.NextSeed, day == 1 ? 2 : 3);
            book.Open(floor, day == 2);
            if (day < 4) Check(floor.ChangeMode(floor.Revision, ServiceMode.Automatic), "automatic");
            for (int i = 0; i < 60 && !floor.Finished; i++)
                Check(floor.Advance(floor.Revision, day == 4), "advance " + floor.Error);
            Check(new ServiceRecords(book.History, day - 1).Employees.Values.Sum(t => t.Completed)
                == (day - 1) * 8, "no pending results");
            var result = book.Close(floor);
            Check(result == book.Close(floor), "idempotent close");
            if (day == 4)
            {
                Check(result.Count(VisitStatus.Timeout) == 8 && result.Sales == 0, "timeout");
                continue;
            }
            foreach (var v in floor.Visits)
            {
                var receipt = result.Visits.Single(x => x.Id == v.Id);
                Check(receipt.Employee == v.Employee && receipt.Guest == v.Guest &&
                    receipt.Satisfaction == v.Score.Total && receipt.Paid == v.Score.Fee, "receipt");
                Check(receipt.Actions.Sum(a => a.Count) == v.Session.ActionCount, "exclude switches");
                switched |= v.Session.ActionCount < v.History.Count;
            }
        }
        Check(switched, "exercise switching");
        foreach (var day in new[] { 3, 4, 3, 4 })
        {
            var stats = new ServiceRecords(book.History, day);
            Check(stats.Employees.Count == 4 && stats.Guests.Count == 2 && stats.Pairs.Count == 4, "keys");
            var sales = new[] { 4000, 3160, 3700, 2920 };
            for (int i = 0; i < 4; i++)
            {
                var t = stats.Pairs[(Staff[i], Guests[i % 2])];
                Check(t.Completed == 6 && t.Sales == sales[i] && stats.Employees[Staff[i]].Sales == sales[i],
                    Staff[i] + " sales " + t.Sales);
                var visits = book.History.SelectMany(d => d.Visits).Where(v => v.Employee == Staff[i]).ToList();
                Check(t.Proficiency.Values.Sum() == visits.Count(v => v.Satisfaction >= 70) &&
                    t.ActionCounts.Values.Sum() == visits.SelectMany(v => v.Actions).Sum(a => a.Count), "credits");
            }
            foreach (var g in Guests)
            {
                var t = stats.Guests[g];
                Check(t.Completed == 12 && t.SatisfiedDays.SequenceEqual(book.History
                    .Where(d => d.Visits.Any(v => v.Guest == g && v.Satisfaction >= 70)).Select(d => d.Day)), "days");
            }
            Check(stats.Guests.Values.Sum(t => t.Sales) == 13780 && book.Balance == 12930, "finance");
        }
        Check(new ServiceRecords(book.History, 0).Pairs.Count == 0, "before opening");
        return $"PASS {checks} checks. 24 completed, 4 pairs x 6, sales={book.TotalSales}, balance={book.Balance}";
    }
}
