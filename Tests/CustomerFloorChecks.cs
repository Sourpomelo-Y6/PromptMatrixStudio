using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class CustomerFloorChecks
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    static readonly string[] Staff = { "A", "B" };
    static readonly string[] Types = { "tea" };

    static ManualFloor Open(DailyLedger book, OpeningConditions morning, string guest, bool off = false, bool pair = false)
    {
        NormalPlaySessionV3 Start(string s, string g, string i, uint seed) =>
            new NormalPlaySessionV3(Types, i, false, seed, (t,a,r) => true,
                (a,b,c,d) => new NormalPlayAsset(a+b+c+d, "mock.png", "line", "description"));
        var floor = new ManualFloor(Staff, new[] { guest }, Start, book.NextSeed,
            schedule: pair ? new[] { 0, 0 } : new[] { 0 }, interactions: Types);
        floor.SetOpening(morning, OpeningConditions.Regulars);
        var last = book.History.LastOrDefault();
        floor.SetSchedule(new WorkSchedule(Staff.ToDictionary(id => id, id =>
            new EmployeeShift(off && id == "A" ? ShiftKind.Off : ShiftKind.FullDay,
                last?.NextFatigue[id] ?? 0))));
        book.Open(floor, Equipment.None, policies: new Dictionary<string,TrainingPolicy>
            { { "B", TrainingPolicy.Service } });
        return floor;
    }

    static void Finish(ManualFloor floor)
    {
        if (floor.Mode != ServiceMode.Automatic)
            Check(floor.ChangeMode(floor.Revision, ServiceMode.Automatic), "auto");
        for (int i = 0; i < 60 && !floor.Finished; i++)
            Check(floor.Advance(floor.Revision), "advance");
        Check(floor.Finished, "close");
    }

    static void Regulars()
    {
        var customers = new CustomerDay(new Dictionary<string,string[]> { {"A",new[]{"x"}}, {"B",new[]{"x","y"}} },
            new Dictionary<string,string[]> { {"g",new[]{"x","y"}} });
        var book = new DailyLedger(Staff, Staff, trainingEnabled:true, customers:customers);
        var progress = new OpeningConditions.Progress();
        OpeningConditions Morning() => progress.Next(book.History, book.Customers);
        for (int day=1; day<=5 && book.Customers.Preferred("g")==null; day++)
        {
            var f = Open(book,Morning(),"g");
            Check(f.Advance(f.Revision) && f.Seat(f.Revision,f.Queue.Single().Id,1,"A","tea"),"regular setup");
            Finish(f);
            book.Close(f);
        }
        var opening = Morning();
        Check(opening.Preferred("g")=="A", "regular acquired");
        var roster = StaffingAdvice.Create(book,StaffingPolicy.Regulars,2,ArrivalKind.Normal,new[]{"g"},opening,Equipment.None);
        Check(roster.Regulars["A"]==1 && roster.Schedule.Shifts["A"].Kind==ShiftKind.FullDay, "regular shift");
        var floor = Open(book,opening,"g",pair:true);
        Check(floor.Advance(floor.Revision),"pair");
        var first = floor.Queue.First();
        Check(floor.Recommend(first.Id).Reason==RecommendationReason.RegularPreference &&
            floor.Seat(floor.Revision,first.Id,1,"A","tea"), "preference over stars");
        var other = floor.Queue.Single();
        Check(floor.Recommend(other.Id).Fallback==PreferenceFallback.Busy,"busy");
        Finish(floor);
        var visits = book.Close(floor).Visits;
        Check(visits[1].Fallback==PreferenceFallback.Busy && visits[1].Employee=="B","automatic backup");
        floor = Open(book,Morning(),"g",true);
        Finish(floor);
        Check(book.Close(floor).Visits.Single().Fallback==PreferenceFallback.DayOff, "off");
        floor = Open(book,Morning(),"g");
        Check(floor.Advance(floor.Revision) && floor.Seat(floor.Revision,floor.Queue.Single().Id,1,"B","tea"),"manual");
        Finish(floor);
        var receipt = book.Close(floor).Visits.Single();
        Check(receipt.Fallback==PreferenceFallback.ManualChoice && receipt.Employee=="B" &&
            receipt.PreferredEmployee=="A", "manual fallback");
    }

    public static string Run()
    {
        Regulars();
        var features = new Dictionary<string,string[]> { {"A",new[]{"x"}}, {"B",new[]{"x","y"}} };
        var guests = new Dictionary<string,string[]> { {"g",new[]{"x","y"}}, {"none",Array.Empty<string>()} };
        var first = new CustomerDay(features, guests);
        features["B"][1] = "other";
        guests["g"][0] = "other";
        var book = new DailyLedger(Staff, Staff, trainingEnabled:true, customers:first);
        var progress = new OpeningConditions.Progress();
        var morning = progress.Next(book.History, book.Customers);
        try { Open(book, morning, "missing"); throw new Exception("accepted missing guest"); }
        catch (ArgumentException) { }
        var f = Open(book, morning, "g");
        try { f.Attach(null); throw new Exception("accepted journal"); }
        catch (InvalidOperationException e) when (e.Message.Contains("顧客")) { }
        Check(f.Advance(f.Revision), "arrival");
        var v = f.Queue.Single();
        var advice = f.Recommend(v.Id);
        Check(advice.Employee=="B" && advice.Reason==RecommendationReason.Affinity, "star priority");
        Check(f.Seat(f.Revision,v.Id,1,"A","tea") && v.State.Matches, "manual override");
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic) && f.Intervene(f.Revision,v.Id), "intervene");
        Check(f.Reserve(f.Revision,v.Id,NormalPlayRulesV2.Direct) && f.Advance(f.Revision) &&
              f.Read(f.Revision,v.Id), "manual action");
        int? quote = v.Session.ManualFeeEstimate;
        Check(f.ConfirmEnd(f.Revision,v.Id) && f.Settle(f.Revision,v.Id)!=null &&
              v.Score.Affinity==5 && quote==v.Paid, "actual employee and estimate");
        Finish(f);
        try { book.Close(f, r=>throw new IOException()); throw new Exception("save"); }
        catch (IOException) { }
        Check(book.Customers==first && first.Completed("A")==0 && book.History.Count==0 &&
              book.TrainingOf("B").LastSettledDay==0, "rollback");
        var posted = book.Close(f);
        Check(book.Close(f)==posted && book.Customers.Completed("A")==1 && book.Customers.Day==2 &&
              book.TrainingOf("B").LastSettledDay==1 && book.TrainingOf("B").Policy==TrainingPolicy.Service,
              "single publication");
        try { Open(book,morning,"g"); throw new Exception("stale"); }
        catch (InvalidOperationException) { }
        f = Open(book,progress.Next(book.History,book.Customers),"none");
        Check(f.Advance(f.Revision), "second arrival");
        v = f.Queue.Single();
        advice = f.Recommend(v.Id);
        Check(advice.Employee=="B" && advice.Reason==RecommendationReason.FewerCompletions, "spread");
        Check(f.Seat(f.Revision,v.Id,1,"B","tea") && !v.State.Matches &&
            f.ConfirmEnd(f.Revision,v.Id) && f.Settle(f.Revision,v.Id)!=null, "cancel");
        Finish(f);
        Check(book.Close(f).Visits.Single().Status==VisitStatus.Cancelled && book.Customers.Completed("B")==0,
            "exclude cancelled");
        f = Open(book,progress.Next(book.History,book.Customers),"g",true);
        Finish(f);
        var auto = f.Visits.Single();
        Check(auto.Employee=="B" && auto.Score.Affinity==8 && auto.Score.BaseFee==NormalPlayScoreV2.FeeBand(auto.Score.Total),
            "auto score after forks");
        book.Close(f);
        return "PASS: roster, affinity, manual intervention, fee, rollback, spread, cancellation, automatic service";
    }
}
