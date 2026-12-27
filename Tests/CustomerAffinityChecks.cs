using System;
using System.Linq;
using PromptMatrixGame.Rules;

public static class CustomerAffinityChecks
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }

    static CustomerMorning Post(CustomerMorning m, params string[] ids) =>
        m.Next(m.Day, ids.Select(id => ("guest", id, 70)));

    public static string Run()
    {
        var ids = new[] { "z", "b", "z", "a", "c", "a" };
        var likes = new CustomerPreferences(ids);
        ids[0] = "x";
        Check(likes.Priority == "z" && likes.Features.SequenceEqual(new[] { "z", "b", "a", "c" }), "order");
        Check(new CustomerPreferences(Array.Empty<string>()).Evaluate(ids).Stars == 0, "empty");
        foreach (var (features, stars, points) in new[] {
            ("",0,0), ("Z",0,0), ("aa",1,3), ("zz",2,5), ("ba",2,5), ("abc",2,5), ("az",3,8), ("azbc",3,8) })
        {
            var result = likes.Evaluate(features.Select(c => c.ToString()));
            Check(result.Stars == stars && result.Points == points && result.Matches == (stars > 0), "stars " + features);
        }
        var all = likes.Evaluate(new[] { "a", "z", "b", "a" });
        Check(all.PriorityMatch && all.OrdinaryMatches.SequenceEqual(new[] { "b", "a" }), "details");

        var start = new CustomerMorning();
        var m = start.Next(1, new[] { ("guest","B",69), ("other","A",100) });
        Check(m.Completed("B") == 1 && m.SatisfiedDays("guest") == 0 && m.SatisfiedDays("other") == 1, "69");
        m = Post(m, "B", "A", "B");
        Check(m.SatisfiedDays("guest") == 1 && m.Record("guest","B").Days == 1 &&
            m.Record("guest","A").Days == 1 && m.Completed("B") == 3, "repeat");
        m = Post(m, "B", "A");
        Check(m.Preferred("guest") == null && m.RegularSince("guest") == null, "two days");
        var regular = Post(m, "B", "A");
        Check(regular.Day == 5 && regular.RegularSince("guest") == 4 && regular.Preferred("guest") == "A", "ordinal");
        Check(m.Day == 4 && Post(m, "B", "A").Completed("A") == regular.Completed("A"), "retry");
        bool refused = false;
        try { Post(regular, "A").Next(regular.Day, Array.Empty<(string,string,int)>()); }
        catch (InvalidOperationException) { refused = true; }
        Check(refused, "duplicate day");
        var gap3 = Post(regular, "B");
        Check(gap3.Preferred("guest") == "A" && gap3.Record("guest","B").Score == 12, "gap 3");
        Check(Post(gap3, "B").Preferred("guest") == "B", "overtake");
        Check(Post(Post(Post(start,"A"),"C"),"B").Preferred("guest") == "B", "latest");

        m = start;
        for (int day = 1; day <= 31; day++)
        {
            m = Post(m, "A", "A");
            var record = m.Record("guest","A");
            Check(record.Score == Math.Min(10, day) + 2 * Math.Min(30, day) &&
                record.Recent == Math.Min(30, day) && record.Last == day && record.Days == day, "cap " + day);
        }
        for (int n = 1; n <= 30; n++) m = Post(m);
        Check(m.Record("guest","A").Score == 10 && m.Preferred("guest") == "A", "expired");

        m = start;
        for (int i = 1; i <= 30; i++)
            m = i <= 10 ? Post(m,"A") : i <= 20 ? Post(m,"B") : Post(m);
        Check(m.Day == 31 && m.Record("guest","A").Recent == 10 && m.Preferred("guest") == "A", "D-30");
        m = Post(m);
        Check(m.Record("guest","A").Recent == 9 && m.Preferred("guest") == "A", "D-31");
        m = Post(m);
        Check(m.Record("guest","B").Score - m.Record("guest","A").Score == 4 &&
            m.Preferred("guest") == "B" && m.RegularSince("guest") == 3, "gap 4 without visit");
        return "PASS: affinity, thresholds, distinct days, ties, retries, rolling window, changes";
    }
}
