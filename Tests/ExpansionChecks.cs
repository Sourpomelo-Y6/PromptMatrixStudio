using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

namespace PromptMatrixGame.Rules
{
    // Compiled only by VerifyStage10H. No change to the shipping constructor, UI or save limits.
    internal sealed partial class ManualFloor
    {
        internal void EnableTestSeat()
        {
            if (SeatCount != 4 || Revision != 0) throw new InvalidOperationException();
            SeatCount = 5;
        }
    }
}

public static class ExpansionChecks
{
    private static readonly string[] Staff = { "staff", "staff2", "staff3", "staff4", "staff5" };
    private static readonly string[] Types = { "A", "B", "C", "D" };
    private static int checks;
    private static void Check(bool valid, string label)
    {
        if (!valid) throw new Exception(label);
        checks++;
    }

    private static int[] Schedule(string scenario, int day)
    {
        if (scenario == "Normal" || scenario == "Growth" || (scenario == "Mixed" && (day == 1 || day == 5)))
            return null;
        if (scenario == "Mixed" && day == 3) return Array.Empty<int>();
        if (scenario == "Late" || (scenario == "Mixed" && day == 2))
            return new[] { 0, 0, 1, 1, 8, 9, 10 };
        return new[] { 0, 0, 1, 1, 5, 6, 7 };
    }

    private static ManualFloor Make(string scenario, int seats, int staff, int capacity, DailyLedger book)
    {
        bool Match(string s, string g) => scenario == "Growth" || g == "match";
        var f = new ManualFloor(Staff.Take(staff), new[] { "match", "other" },
            (s, g, i, n) => new NormalPlaySessionV3(Types, i, Match(s,g), n,
                (id, a, r) => id == "A" || id == "B" ||
                    (id == "C" && (a == NormalPlayRulesV2.Match || a == NormalPlayRulesV2.Direct)),
                (a, b, c, d) => new NormalPlayAsset($"{a}-{b}-{c}-{d % 3 + 1}", "mock.png", "台詞", "描写")),
            book.NextSeed, seats: 4, capacity: capacity, schedule: Schedule(scenario, book.NextDay),
            interactions: Types, affinity: Match);
        if (seats == 5) f.EnableTestSeat();
        f.SetOpening(new OpeningConditions(new ServiceRecords(book.History, book.History.Count)), 3);
        return f;
    }

    public static string Run(string directory)
    {
        using var days = new StreamWriter(Path.Combine(directory, "days.csv"));
        using var visits = new StreamWriter(Path.Combine(directory, "visits.csv"));
        days.WriteLine("Scenario,Seats,Staff,Waiting,Day,Completed,Full,Timeout,Closing,Sales,Expenses,Net,Balance,Fifth");
        visits.WriteLine("Scenario,Seats,Staff,Waiting,Day,Number,Guest,Arrival,Seated,Seat,Employee,Turns,Status,Fee,Score,Preferred,Reason,Fallback");
        int count = 0;
        foreach (string scenario in new[] { "Normal", "Growth", "Mixed", "Late", "Early" })
        foreach (int capacity in new[] { 2, 3 })
        foreach (int staff in new[] { 4, 5 })
        {
            var baseline = new List<FloorVisit[]>();
            foreach (int seats in new[] { 4, 5 })
            {
                var book = new DailyLedger();
                int improved = 0, additional = 0, delta = 0;
                for (int day = 1; day <= 5; day++)
                {
                    string key = $"{scenario},{seats},{staff},{capacity},{day}";
                    var f = Make(scenario, seats, staff, capacity, book);
                    book.Open(f, capacity == 3 && day == 1);
                    Check(f.ChangeMode(f.Revision, ServiceMode.Automatic), key);
                    for (int step = 0; !f.Finished && step < 50; step++)
                    {
                        Check(f.Advance(f.Revision), key + " " + f.Error);
                        Check(f.Occupied.Count() <= Math.Min(seats, staff) &&
                            f.Occupied.Select(v => v.Employee).Distinct().Count() == f.Occupied.Count(), key);
                    }
                    var result = book.Close(f);
                    int fifth = f.Visits.Count(v => v.Seat == 5);
                    Check(f.Finished && result.Sales == f.Sales && result.Visits.Count == f.Completed +
                        result.Count(VisitStatus.Full) + result.Count(VisitStatus.Timeout) + result.Count(VisitStatus.Closing), key);
                    Check(staff == 5 || fifth == 0, "staff limit");
                    if (scenario == "Normal" && day == 3 && seats == 4 && staff == 4)
                        Check(book.TotalSales == 13780 && f.Completed == 8, "9-G baseline");
                    days.WriteLine($"{key},{f.Completed},{result.Count(VisitStatus.Full)},{result.Count(VisitStatus.Timeout)},{result.Count(VisitStatus.Closing)},{f.Sales},{result.Expenses},{result.Net},{book.Balance},{fifth}");
                    foreach (var v in f.Visits)
                    {
                        count++;
                        visits.WriteLine($"{key},{v.Number},{v.Guest},{v.Arrival},{v.SeatedAt},{v.Seat},{v.Employee},{v.State?.Turns},{v.Status},{v.Paid},{v.Score?.Total},{v.Advice?.PreferredEmployee},{v.Advice?.Reason},{v.Advice?.Fallback}");
                    }
                    if (seats == 4) { baseline.Add(f.Visits.ToArray()); continue; }
                    var before = baseline[day - 1];
                    Check(before.Length == f.Visits.Count, key);
                    int gain = f.Completed - before.Count(v => v.Status == VisitStatus.Completed);
                    if (gain > 0) improved++;
                    additional += gain;
                    delta += f.Sales - before.Sum(v => v.Paid ?? 0);
                    foreach (var v in f.Visits)
                    {
                        var old = before[v.Number - 1];
                        Check(v.Guest == old.Guest && v.Arrival == old.Arrival, "same demand");
                        if (staff == 4) Check((v.Status,v.Employee,v.SeatedAt,v.Paid) ==
                            (old.Status,old.Employee,old.SeatedAt,old.Paid), "negative control");
                        if (old.Paid.HasValue && v.Paid.HasValue)
                            Check(v.Paid == old.Paid && v.Score.Total == old.Score.Total, "common charge");
                    }
                }
                if (seats == 5) Console.WriteLine($"{scenario} staff={staff} wait={capacity} improved={improved} completed={additional:+0;-0;0} sales={delta:+0;-0;0}");
            }
        }
        return $"PASS {checks} checks, 200 days, {count} visits";
    }
}
