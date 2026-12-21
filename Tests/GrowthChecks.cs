using System;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class GrowthChecks
{
    private static int checks;
    private static string root;
    private static readonly string[] Types = { "X", "Y" };

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        checks++;
    }

    private static ManualFloor Make(uint seed, int seats, int capacity, string missing = "",
        bool affinity = false, int[] schedule = null) =>
        new ManualFloor(new[] { "B", "A" }, new[] { "guest" },
            (s, g, i, n) => new NormalPlaySessionV3(Types, i, true, n,
                (t, a, r) => !missing.Contains(s + t),
                (t, a, r, v) => new NormalPlayAsset("mock", "mock.png", "台詞", "描写")),
            seed, seats, capacity: capacity, schedule: schedule ?? new[] { 0, 11 },
            interactions: Types, affinity: (s, g) => affinity && s == "A");

    internal static BusinessSave ReadGrowth(string directory, Guid id, bool create = false) =>
        new BusinessSave(directory, StudioStorage.ResolveDataFile, new string('b', 64), id,
            (seed, seats, capacity) => Make(seed, seats, capacity, seed <= 3 ? "AXBX" : ""), create);

    private static BusinessSave Load(Guid id, bool create = false) => ReadGrowth(root, id, create);

    private static void ManualDay(ManualFloor f, string employee)
    {
        Check(f.ChangeMode(f.Revision, ServiceMode.SemiAutomatic), "semi");
        while (!f.Finished)
        {
            if (f.CanSeat)
            {
                var id = f.Queue.First().Id;
                Check(f.Seat(f.Revision, id, 1, employee, "Y"), "choose " + employee);
            }
            Check(f.Advance(f.Revision), "manual seat, automatic actions " + f.Error);
        }
    }

    private static void Ranking(OpeningConditions morning)
    {
        ManualFloor Scenario(string missing = "", bool affinity = false, bool legacy = false)
        {
            var f = Make(7, 2, 2, missing, affinity, new[] { 0, 0 });
            f.SetOpening(morning, legacy ? 1 : 2);
            Check(f.Advance(f.Revision), "arrive");
            return f;
        }
        var floor = Scenario();
        var id = floor.Queue.First().Id;
        var revision = floor.Revision;
        var advice = floor.Recommend(id);
        Check(advice.Employee == "B" && advice.Initial == "X" && advice.SkilledInteraction == "Y" &&
            advice.Reason == RecommendationReason.Skill, "trained B, preserve first action");
        Check(floor.Recommend(id, "X").Employee == "A" && floor.Recommend(id, "Y").Employee == "B" &&
            floor.Recommend(id, "unknown") == null && floor.Revision == revision && !floor.Occupied.Any(), "preview");
        Check(floor.Seat(revision, id, 1, "B", "Y") && floor.Recommend(id) == null, "choose B");
        var second = floor.Queue.Single().Id;
        Check(floor.Recommend(second).Reason == RecommendationReason.OnlyAvailable &&
            floor.Recommend(second).Employee == "A" && !floor.Seat(revision, second, 2, "A", "X"), "busy and stale");

        foreach (var test in new[] {
            ("BY", false, "A", RecommendationReason.EmployeeId),
            ("", true, "A", RecommendationReason.Affinity),
            ("AXAY", false, "B", RecommendationReason.OnlyAvailable),
            ("BX", false, "B", RecommendationReason.Skill) })
        {
            var f = Scenario(test.Item1, test.Item2);
            var pick = f.Recommend(f.Queue.First().Id);
            Check(pick.Employee == test.Item3 && pick.Reason == test.Item4, "ranking " + test.Item1);
        }

        var none = Scenario("AXAYBXBY");
        Check(none.Recommend(none.Queue.First().Id) == null &&
            none.ChangeMode(none.Revision, ServiceMode.Automatic), "no candidates");
        while (none.Queue.Any()) Check(none.Advance(none.Revision), "keep waiting");
        Check(none.Visits.All(v => v.Status == VisitStatus.Timeout), "original deadline");

        foreach (bool legacy in new[] { true, false })
        {
            var f = Scenario(legacy: legacy);
            Check(f.ChangeMode(f.Revision, ServiceMode.Automatic) && f.Advance(f.Revision), "auto");
            Check(f.Visits[0].Employee == (legacy ? "A" : "B") && f.Visits[0].Session.InteractionId == "X" &&
                f.Visits[1].Employee != f.Visits[0].Employee, "priority and availability");
        }
    }

    public static string Run(string directory, string legacy)
    {
        root = directory;
        if (!string.IsNullOrEmpty(legacy))
        {
            var old = new BusinessSave(root, StudioStorage.ResolveDataFile, new string('d', 64),
                Guid.Parse(legacy), ProgressionSaveChecks.Factory, false);
            Check(old.RuleVersion == 1 && old.History.Count == 5 && old.Opening.Skilled("staff", "A"), "10-D");
            old.Open(old.Generation, 2);
            Check(!old.Floor.GrowthEnabled, "old policy");
        }
        var b = Load(Guid.NewGuid(), true);
        for (int day = 1; day <= 2; day++)
        {
            b.Open(b.Generation, 2);
            ManualDay(b.Floor, "B");
            var result = b.Close(b.Generation);
            Check(result.Visits.All(v => v.RecommendedEmployee == "A" && v.Employee == "B"), "fixed all day");
            b.PrepareNext(b.Generation);
            b = Load(b.Id);
        }
        var totals = new ServiceRecords(b.History, 2).Employees["B"];
        Check(totals.Completed == 4 && totals.Proficiency["Y"] >= 3 && b.Opening.Skilled("B", "Y"), "growth " + string.Join(",", totals.Proficiency) + " scores " +
            string.Join(",", b.History.SelectMany(d => d.Visits).Select(v => v.Satisfaction + v.MainInteraction)));
        Ranking(b.Opening);
        b.Open(b.Generation, 2);
        var baseline = Make(4, 2, 2);
        ManualDay(baseline, "A");
        ManualDay(b.Floor, "A");
        b.Close(b.Generation);
        b = Load(b.Id);
        var day3 = b.History[2];
        Check(day3.Visits.All(v => v.Employee == "A" && v.RecommendedEmployee == "B" &&
            v.Reason == RecommendationReason.Skill && v.SkilledInteraction == "Y"), "override persisted");
        Check(day3.Visits.Select(v => (v.Satisfaction, v.Paid)).SequenceEqual(
            baseline.Visits.Select(v => ((int?)v.Score.Total, v.Paid))), "same score and fee");
        b.PrepareNext(b.Generation);
        b.Open(b.Generation, 2);
        var f = b.Floor;
        Check(f.ChangeMode(f.Revision, ServiceMode.Automatic) && f.Advance(f.Revision) &&
            f.Advance(f.Revision), "automatic day 4");
        b = Load(b.Id);
        Check(b.Floor.Occupied.Single().Employee == "B" &&
            b.Floor.Occupied.Single().Advice.Reason == RecommendationReason.RegularPreference &&
            b.Opening.Preferred("guest") == "B", "mid-service restore");
        while (!b.Floor.Finished) Check(b.Floor.Advance(b.Floor.Revision), "finish");
        b.Close(b.Generation);
        Check(Load(b.Id).History[3].Visits.All(v => v.Employee == "B" && v.RecommendedEmployee == "B"), "replay");
        var final = new ServiceRecords(Load(b.Id).History, 4);
        Check(final.Recommendations == 8 && final.AcceptedRecommendations == 2, "accepted recommendations");
        return $"PASS {checks} checks. Experience={totals.Completed}, Y={totals.Proficiency["Y"]}, manual sales={day3.Sales}, 10-D={!string.IsNullOrEmpty(legacy)}";
    }
}
