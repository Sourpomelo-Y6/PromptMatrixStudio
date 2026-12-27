using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;

public static class CampaignChecks
{
    static readonly string[] Guests = { "new", "regular", "left" };
    static string Preferred(string g) => g == "regular" ? "staff" : null;
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static CampaignMorning Morning(uint seed, int day, ArrivalKind kind = ArrivalKind.Normal,
        int early = 2, int late = 2, bool empty = false)
    {
        var plan = new ArrivalPlan(day, kind, Guests, Preferred);
        var seen = new HashSet<string>(Guests);
        if (!empty) seen.Remove("new");
        var result = new CampaignMorning(seed, plan, Guests, seen, g => !empty && g == "regular",
            Preferred, 4, early, late);
        seen.Clear();
        return result;
    }

    static CampaignArrival[] From(CampaignPlan p, ArrivalSource source) =>
        p.Arrivals.Where(v => v.Source == source).ToArray();

    static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("accepted invalid input");
    }

    static void CheckHistory()
    {
        var staff = new[]{"s1","s2","s3","s4"};
        var book = new DailyLedger(staff, staff, equipmentEnabled:true, trainingEnabled:true);
        var progress = new OpeningConditions.Progress();
        var block = new ArrivalBlock(42);
        var morning = progress.Next(book.History);
        var natural = block.Plan(morning, Guests, book.History);
        var forecast = StaffingAdvice.Create(book, StaffingPolicy.Forecast, 4, natural.Kind, Guests, morning);
        var first = CampaignMorning.FromHistory(42,natural,Guests,morning,book.History,4,forecast);
        Check(first.Preview(CampaignAd.Social).AdCount >= 2, "empty history");
        var floor = new ManualFloor(staff, Guests,
            (s,g,i,n)=>new NormalPlaySessionV3(new[]{"A"}, i, false, n, (a,b,c)=>true,
                (a,b,c,d)=>new NormalPlayAsset("mock","mock.png","台詞","描写")),
            book.NextSeed, 4, schedule:new[]{0,0,0}, interactions:new[]{"A"});
        floor.SetOpening(morning,5);
        floor.SetSchedule(forecast.Schedule);
        book.Open(floor,Equipment.None);
        for (int i=0; i<25 && !floor.Finished; i++) Check(floor.Advance(floor.Revision,true),"advance");
        var result = book.Close(floor);
        Check(result.Visits.Count == 3 && result.Visits.All(v=>v.Status != VisitStatus.Completed), "lost visits");
        morning = progress.Next(book.History);
        natural = block.Plan(morning, Guests, book.History);
        forecast = StaffingAdvice.Create(book, StaffingPolicy.Forecast, 4, natural.Kind, Guests, morning);
        var next = CampaignMorning.FromHistory(42,natural,Guests,morning,book.History,4,forecast);
        Check(next.Preview(CampaignAd.Social).Issue == CampaignIssue.NoNewGuests, "lost visits count");
        Check(first.Preview(CampaignAd.Social).AdCount >= 2, "immutable snapshot");
    }

    public static string Run()
    {
        CheckHistory();
        Reject(()=>new CampaignCalendar(0));
        Reject(()=>Morning(1,1).Preview((CampaignAd)99));
        Reject(()=>Morning(1,1).Preview(CampaignAd.Social,spread:true));
        Reject(()=>Morning(1,1).Preview(CampaignAd.Flyer).Check(1000,-1));
        for (int day = 1; day <= 365; day++)
        {
            var c = new CampaignCalendar(day);
            int d = (day - 1) % 120;
            Check((int)c.Season == d / 30 && c.SeasonDay == d % 30 + 1, "season");
            Check(c.Active == (d % 30 >= 27) && c.Announced == (d % 30 >= 20 && d % 30 < 27), "notice");
            var p = Morning(1, day).Preview(CampaignAd.None, true);
            Check(p.Issue == (c.Active ? CampaignIssue.None : CampaignIssue.OutsideEvent), "event date");
            Check(p.Total == (c.Active ? 300 : 0), "event fee");
            if (!c.Active) continue;
            var events = From(p, ArrivalSource.Event);
            Check(events.Length == (d / 30 == 1 ? 4 : 3), "event size");
            if (d < 30) Check(events.All(v => v.Guest == "new"), "spring");
            if (d >= 60 && d < 90) Check(events.All(v => v.Guest == "regular"), "autumn");
            if (d >= 90) Check(events.Select(v => v.Time).SequenceEqual(new[]{2,8,14}), "winter");
        }
        foreach (int day in new[]{28,88})
        {
            var empty = Morning(1, day, empty:true);
            Check(empty.Preview(CampaignAd.Social).Issue == CampaignIssue.NoNewGuests, "depleted");
            Check(empty.Preview(CampaignAd.Regulars).Issue == CampaignIssue.NoRegulars, "no regular");
            var fallback = empty.Preview(CampaignAd.None, true);
            Check(fallback.EventFallback && fallback.EventCount == 3 && fallback.Total == 300, "fallback");
        }
        var noPick = new CampaignMorning(1, new ArrivalPlan(1, ArrivalKind.Normal, Guests, g => null),
            Guests, new HashSet<string>(Guests), g => g == "regular", g => null, 2, 1, 1);
        Check(noPick.Preview(CampaignAd.Regulars).AdCount > 0, "regular without request");
        var tie = Morning(0, 1).Preview(CampaignAd.Flyer, spread:true);
        Check(From(tie, ArrivalSource.Advertisement).Any(v => v.Time == 13), "late tie");
        var split = Enumerable.Range(0,128).Select(seed=>Morning((uint)seed,1)
            .Preview(CampaignAd.Flyer,spread:true)).First(p=>p.AdCount==2);
        Check(From(split, ArrivalSource.Advertisement).Select(v=>v.Time).SequenceEqual(new[]{0,13}),
            "recompute spare after each slot");
        for (int day=1; day<=120; day++)
        {
            var histogram = new int[6];
            int single = 0;
            for (uint seed=0; seed<256; seed++)
            {
                var sample = Morning(seed, day);
                if (sample.Preview(CampaignAd.Flyer).AdCount == 1) single++;
                histogram[sample.Preview(CampaignAd.Large).AdCount]++;
            }
            Check(single >= 80 && single <= 176 && histogram.Skip(3).All(n=>n>=45 && n<=125),
                "slot distribution day " + day);
        }
        var counts = new HashSet<(CampaignAd,int)>();
        var times = new HashSet<int>();
        int cases = 0, full = 0, partial = 0, max = 0, triples = 0;
        foreach (ArrivalKind kind in Enum.GetValues(typeof(ArrivalKind)))
        foreach (int day in new[]{28,58,88,118})
        for (uint seed = 0; seed < 128; seed++)
        {
            var morning = Morning(seed, day, kind);
            var baseline = morning.Preview(CampaignAd.None);
            var natural = baseline.Natural;
            Check(baseline.Check(-100, 1000) == CampaignIssue.None && baseline.Total == 0, "ordinary opening");
            var events = From(morning.Preview(CampaignAd.None,true), ArrivalSource.Event);
            foreach (var (ad,price,low,high) in new[]{
                (CampaignAd.None,0,0,0), (CampaignAd.Flyer,300,1,2), (CampaignAd.Social,300,2,3),
                (CampaignAd.Regulars,250,1,2), (CampaignAd.Large,600,3,5) })
            {
                cases++;
                var p = morning.Preview(ad,true);
                var plain = morning.Preview(ad);
                var ads = From(p, ArrivalSource.Advertisement);
                var original = From(p, ArrivalSource.Natural);
                Check(original.Select(v=>v.Time).SequenceEqual(natural.Times) &&
                    original.Select(v=>v.Guest).SequenceEqual(natural.Guests) &&
                    original.Select(v=>v.Preferred).SequenceEqual(natural.PreferredEmployees), "natural");
                Check(baseline.Arrivals.SequenceEqual(original), "no campaign equivalence");
                Check(ReferenceEquals(natural,p.Natural) && p.Arrivals.SequenceEqual(morning.Preview(ad,true).Arrivals), "replay");
                Check(p.Arrivals.SequenceEqual(p.Arrivals.OrderBy(v=>v.Time).ThenBy(v=>v.Source)), "stable order");
                if (p.Arrivals.GroupBy(v=>v.Time).Any(g=>g.Select(v=>v.Source).Distinct().Count()==3)) triples++;
                Check(ads.SequenceEqual(From(plain,ArrivalSource.Advertisement)), "independent ad");
                Check(ads.Length >= low && ads.Length <= high && p.AdCost == price, "ad");
                counts.Add((ad,ads.Length));
                foreach (var v in ads)
                {
                    times.Add(v.Time);
                    Check(v.Time >= 0 && v.Time <= 16 && v.Preferred == Preferred(v.Guest), "guest");
                    if (ad == CampaignAd.Social) Check(v.Guest == "new", "new only");
                    if (ad == CampaignAd.Regulars) Check(v.Guest == "regular", "regular only");
                }
                int available = Math.Min(5 - ads.Length, events.Length);
                Check(p.EventCount == available && p.Trimmed == events.Length - available, "cap");
                Check(p.Total == price + (available == 0 ? 0 : 300), "charge");
                if (available == events.Length) Check(From(p,ArrivalSource.Event).SequenceEqual(events), "event draws");
                if (available == 0)
                {
                    full++;
                    Check(p.Check(long.MaxValue,0) == CampaignIssue.EventFull, "full");
                }
                else
                {
                    if (p.Trimmed > 0) partial++;
                    Check(p.Check(1700+p.Total,200) == CampaignIssue.None &&
                        p.Check(1699+p.Total,200) == CampaignIssue.InsufficientFunds &&
                        p.Check(long.MinValue,long.MaxValue) == CampaignIssue.InsufficientFunds, "reserve");
                }
                max = Math.Max(max,p.Arrivals.Count);
                Check(p.StaffingKind == (p.Arrivals.Count >= 10 ? ArrivalKind.Busy : kind), "forecast");
                if (ad == CampaignAd.Flyer)
                {
                    var spread = From(morning.Preview(ad,spread:true), ArrivalSource.Advertisement);
                    Check(spread.Select(v=>v.Guest).OrderBy(x=>x).SequenceEqual(ads.Select(v=>v.Guest).OrderBy(x=>x)), "spread guests");
                }
            }
        }
        Check(times.Count == 17 && counts.Count == 10 && full > 0 && partial > 0 && max == 15 && triples > 0, "coverage");
        return $"365 days, {cases} previews, full={full}, trimmed={partial}, maximum={max}, triple ties={triples}";
    }
}
