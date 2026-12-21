using System;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class RegularChecks
{
    private static int checks;
    private static string root;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    // Fixed session seed makes every completed test service satisfy the threshold.
    private static ManualFloor Floor(uint seed, int seats, int capacity, int[] times,
        bool absent = false, bool missing = false, bool single = false) =>
        new ManualFloor(absent ? new[] { "A" } : new[] { "A", "B" },
            single ? new[] { "X" } : new[] { "X", "Y" },
            (s, g, i, n) => new NormalPlaySessionV3(new[] { "talk" }, i, true, 2u,
                (t, a, r) => !missing || s != "B",
                (t, a, r, v) => new NormalPlayAsset("mock", "mock.png", "台詞", "描写")),
            seed, seats, close: times.Last() + 11, capacity: capacity, schedule: times,
            interactions: new[] { "talk" }, affinity: (s, g) => s == "A");

    private static BusinessSave Load(Guid id, bool create = false) =>
        new BusinessSave(root, StudioStorage.ResolveDataFile, new string('c', 64), id,
            (seed, seats, capacity) => Floor(seed, seats, capacity,
                seed <= 4 ? new[] { 0, 11, 22, 33 } : new[] { 0, 0 }), create);

    private static void Choose(ManualFloor f, string assignments)
    {
        Check(f.ChangeMode(f.Revision, ServiceMode.SemiAutomatic), "semi");
        int index = 0;
        while (!f.Finished)
        {
            if (f.CanSeat)
                Check(f.Seat(f.Revision, f.Queue.First().Id, 1, assignments[index++].ToString(), "talk"), "seat");
            Check(f.Advance(f.Revision), "serve");
        }
        Check(f.Completed == assignments.Length, "complete");
    }

    private static void TiesAndCancellation()
    {
        var book = new DailyLedger();
        foreach (var order in new[] { "AB", "-", "BA", "BA", "B", "A" })
        {
            var f = Floor(book.NextSeed, 2, 2, order.Length == 2 ? new[] { 0, 11 } : new[] { 0 }, single: true);
            book.Open(f);
            if (order == "-")
            {
                Check(f.Advance(f.Revision), "arrival");
                var id = f.Queue.Single().Id;
                Check(f.Seat(f.Revision, id, 1, "A", "talk") && f.ConfirmEnd(f.Revision, id) &&
                    f.Settle(f.Revision, id) != null, "cancel");
                while (!f.Finished) Check(f.Advance(f.Revision), "clock");
            }
            else Choose(f, order);
            book.Close(f);
        }
        OpeningConditions At(int day) => new OpeningConditions(new ServiceRecords(book.History, day));
        Check(At(3).RegularSince("X") == null, "same-day repeats and cancellation");
        Check(At(4).RegularSince("X") == 4 && At(4).Preferred("X") == "A", "ordinal tie");
        Check(At(5).Preferred("X") == "B", "more days");
        Check(At(6).Preferred("X") == "A" && At(6).RegularSince("X") == 4, "recent tie, fixed date");
    }

    private static void Alternatives(OpeningConditions opening)
    {
        foreach (bool absent in new[] { true, false })
        {
            var f = Floor(5, 2, 2, new[] { 0 }, absent, !absent);
            f.SetOpening(opening, 3);
            Check(f.ChangeMode(f.Revision, ServiceMode.Automatic) &&
                f.Advance(f.Revision) && f.Advance(f.Revision), "fallback");
            var advice = f.Occupied.Single().Advice;
            Check(advice.Employee == "A" && advice.PreferredEmployee == "B" &&
                advice.Fallback == (absent ? PreferenceFallback.Absent : PreferenceFallback.NoInteraction),
                "fallback reason");
        }
        var waiting = Floor(5, 2, 2, new[] { 0, 0 });
        waiting.SetOpening(opening, 3);
        Check(waiting.ChangeMode(waiting.Revision, ServiceMode.SemiAutomatic) &&
            waiting.Advance(waiting.Revision), "wait");
        Check(waiting.Seat(waiting.Revision, waiting.Queue.First().Id, 1, "B", "talk"), "first request");
        var last = waiting.Queue.Single();
        for (int i = 3; i > 0; i--)
        {
            Check(waiting.Remaining(last) == i && waiting.Recommend(last.Id).Fallback == PreferenceFallback.Busy,
                "deadline");
            Check(waiting.Advance(waiting.Revision, true), "defer");
        }
        Check(last.Status == VisitStatus.Timeout && waiting.Recommend(last.Id) == null &&
            !waiting.Seat(waiting.Revision, last.Id, 2, "A", "talk"), "expired");
    }

    public static string Run(string directory, string legacy)
    {
        root = directory;
        if (!string.IsNullOrEmpty(legacy))
        {
            var old = GrowthChecks.ReadGrowth(root, Guid.Parse(legacy));
            Check(old.RuleVersion == 2 && old.Opening.Preferred("guest") == "B" &&
                old.History[3].Visits.All(v => v.Reason == RecommendationReason.Skill &&
                    v.PreferredEmployee == null), "old growth replay");
            old.PrepareNext(old.Generation);
            old.Open(old.Generation, 2);
            Check(old.Floor.GrowthEnabled && !old.Floor.RegularsEnabled, "old next day");
        }
        TiesAndCancellation();
        var b = Load(Guid.NewGuid(), true);
        for (int day = 1; day <= 3; day++)
        {
            b.Open(b.Generation, 2);
            Choose(b.Floor, "BBBB");
            var result = b.Close(b.Generation);
            Check(result.Visits.All(v => v.PreferredEmployee == null && v.Satisfaction >= 70),
                "unchanged through closing");
            b.PrepareNext(b.Generation);
            b = Load(b.Id);
            Check(new ServiceRecords(b.History, day).Guests["X"].SatisfiedDays.Count == day, "one per day");
        }
        Check(b.Opening.RegularSince("X") == 3 && b.Opening.RegularSince("Y") == 3, "regulars");
        Alternatives(b.Opening);
        b.Open(b.Generation, 2);
        var f = b.Floor;
        Check(f.ChangeMode(f.Revision, ServiceMode.Automatic) && f.Advance(f.Revision) &&
            f.Advance(f.Revision), "compete");
        b = Load(b.Id);
        f = b.Floor;
        Check(f.Visits[0].Employee == "B" && f.Visits[0].Advice.Reason == RecommendationReason.RegularPreference &&
            f.Visits[1].Employee == "A" && f.Visits[1].Advice.Fallback == PreferenceFallback.Busy, "first wins");
        while (!f.Finished) Check(f.Advance(f.Revision), "finish");
        b.Close(b.Generation);
        b.PrepareNext(b.Generation);
        b.Open(b.Generation, 2);
        f = b.Floor;
        Check(f.ChangeMode(f.Revision, ServiceMode.SemiAutomatic) && f.Advance(f.Revision), "manual");
        Check(f.Seat(f.Revision, f.Queue.First().Id, 1, "A", "talk") &&
            f.Seat(f.Revision, f.Queue.Single().Id, 2, "B", "talk"), "override");
        while (!f.Finished) Check(f.Advance(f.Revision), "finish override");
        b.Close(b.Generation);
        b = Load(b.Id);
        var stats = new ServiceRecords(b.History, 5);
        Check(stats.PreferenceRequests == 4 && stats.PreferencesMet == 2 &&
            stats.Substitutions[PreferenceFallback.Busy] == 1 &&
            stats.Substitutions[PreferenceFallback.ManualChoice] == 1, "posted counts");
        Check(b.Opening.RegularSince("Y") == 3 && b.Opening.Preferred("Y") == "B", "stable");
        return $"PASS {checks} checks. Requests=4, met=2, busy=1, manual=1, 10-E={!string.IsNullOrEmpty(legacy)}";
    }
}
