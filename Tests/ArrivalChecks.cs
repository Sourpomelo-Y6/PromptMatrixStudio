using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class ArrivalChecks
{
    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static readonly string[] Guests = { "match", "other" };
    private static readonly string[] Types = { "A", "B", "C", "D" };
    private static readonly string[] Staff = { "staff", "staff2", "staff3", "staff4" };
    private static bool Match(string s, string g) => g == "match";
    private static NormalPlaySessionV3 Start(string s, string g, string i, uint n) =>
        new NormalPlaySessionV3(Types, i, Match(s,g), n,
            (id, a, r) => id == "A" || id == "B" ||
                (id == "C" && (a == NormalPlayRulesV2.Match || a == NormalPlayRulesV2.Direct)),
            (a,b,c,d) => new NormalPlayAsset($"{a}-{b}-{c}-{d % 3 + 1}", "mock.png", "台詞", "描写"));

    private static void Blocks()
    {
        var endings = new HashSet<string>();
        var orders = new HashSet<string>();
        for (uint seed = 1; seed <= 100; seed++)
        {
            var a = new ArrivalBlock(seed);
            var b = new ArrivalBlock(seed);
            int streak = 0;
            ArrivalKind prior = ArrivalKind.Normal;
            Check(a.Days[0] == ArrivalKind.Normal, "first");
            for (int k = 0; k < 37; k++, a = a.Next(), b = b.Next())
            {
                Check(a.FirstDay == 1 + k*10 && a.Days.SequenceEqual(b.Days), "replay");
                if (k == 0) orders.Add(string.Join(",",a.Days));
                var counts = new int[5];
                foreach (var kind in a.Days)
                {
                    counts[(int)kind]++;
                    streak = (int)kind < 2 ? 0 : streak+1;
                    Check(streak <= 2 && !(kind == prior && ((int)kind == 2 || (int)kind == 3)), "peak");
                    prior = kind;
                }
                Check(counts.SequenceEqual(new[] {4,1,2,2,1}), "frequency");
                if (k < 36) endings.Add($"{a.Days[8]}-{a.Days[9]}");
            }
        }
        // 25 ordered pairs minus Quiet/Busy (one each) and repeated Early/Late.
        Check(endings.Count == 21 && orders.Count > 1, "boundary coverage " + endings.Count);
    }

    private static void Forecast()
    {
        string[] times = { "0,0,3,5,8,10,13,16", "0,4,8,12,16", "0,0,1,1,5,6,7",
            "0,0,1,1,8,9,10", "0,0,3,5,8,9,10,11,13,16" };
        string[] text = { "7～8人・分散", "4～6人・少なめ", "7～8人・前半に集中",
            "7～8人・後半に第2波", "9～10人・終日多め" };
        for (int i=0; i<5; i++)
        {
            var p = new ArrivalPlan(1,(ArrivalKind)i,Guests,_=>null);
            foreach (var mode in new[] { ServiceMode.Manual, ServiceMode.SemiAutomatic })
            {
                var floor = p.Open(Staff, Start, 2, 4, 2, Types, Match);
                if (floor.Mode != mode) Check(floor.ChangeMode(floor.Revision, mode), "switch");
                for (int step = 0; step < 50 && !floor.Finished; step++)
                    Check(floor.Advance(floor.Revision, true), "defer");
                Check(floor.Finished && floor.Visits.Select(v => v.Arrival).SequenceEqual(p.Times)
                    && floor.Visits.Select(v => v.Guest).SequenceEqual(p.Guests), "mode arrivals");
            }
            Check(string.Join(",",p.Times)==times[i] && p.Outlook==text[i] &&
                p.RegularBand=="0件" && !p.PreferenceOverlap, "pattern");
        }
        var ids = Enumerable.Range(0,8).Select(i=>i.ToString()).ToArray();
        string[] bands = { "0件","1～2件","1～2件","3～4件","3～4件","5件以上" };
        for(int n=0;n<=5;n++)
        {
            var p = new ArrivalPlan(1,ArrivalKind.Normal,ids,g=>int.Parse(g)<n ? g : null);
            Check(!p.PreferenceOverlap && p.RegularBand==bands[n], "distinct");
        }
        Check(new ArrivalPlan(1,ArrivalKind.Normal,ids,g=>g=="0" || g=="2" ? "x":null).PreferenceOverlap,"3");
        Check(new ArrivalPlan(1,ArrivalKind.Normal,ids,_=>"x").PreferenceOverlap,"simultaneous");
        var one = new[] { "only" };
        var q = new ArrivalPlan(1,ArrivalKind.Quiet,one,_=>"x");
        one[0]="changed";
        Check(!q.PreferenceOverlap && q.Guests.All(g=>g=="only") && q.RegularBand=="5件以上","4");
    }

    private static string[] Play(DailyLedger book, ArrivalPlan p, int seats, int cap, bool legacy=false)
    {
        var f = legacy ? new ManualFloor(Staff,Guests,Start,book.NextSeed,seats,capacity:cap,
            interactions:Types,affinity:Match) : p.Open(Staff,Start,book.NextSeed,seats,cap,Types,Match);
        f.SetOpening(new OpeningConditions(new ServiceRecords(book.History,book.History.Count)),3);
        book.Open(f,cap==3 && book.NextDay==1);
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
        for(int n=0;n<60 && !f.Finished;n++) Check(f.Advance(f.Revision),f.Error);
        Check(f.Finished && f.Visits.Select(v=>v.Arrival).SequenceEqual(p.Times) &&
            f.Visits.Select(v=>v.Guest).SequenceEqual(p.Guests),"arrivals");
        book.Close(f);
        return f.Visits.Select(v=>$"{v.Guest},{v.Arrival},{v.Employee},{v.Status},{v.Paid},{v.Score?.Total},{v.SeatedAt}").ToArray();
    }

    public static string Run(string directory)
    {
        Blocks();
        Forecast();
        var baseline = new DailyLedger();
        var normal = new DailyLedger();
        for(int day=1; day<=3; day++)
        {
            var p = new ArrivalPlan(day,ArrivalKind.Normal,Guests,_=>null);
            Check(Play(baseline,p,4,2,true).SequenceEqual(Play(normal,p,4,2)), "legacy");
        }
        Check(normal.TotalSales==13780,"9G");
        using var log = new StreamWriter(Path.Combine(directory,"days.csv"));
        log.WriteLine("Seats,Capacity,Day,Kind,Visits,Sales,Regulars,Overlap");
        var expected = new List<string>();
        for(int seats=2;seats<=4;seats++)
        for(int cap=2;cap<=3;cap++)
        {
            var book=new DailyLedger();
            var block=new ArrivalBlock(42);
            int total=0;
            for(int day=1;day<=30;day++)
            {
                if(day>block.FirstDay+9) block=block.Next();
                var morning=new OpeningConditions(new ServiceRecords(book.History,day-1));
                var p=block.Plan(morning,Guests);
                Check(p.Day==day && p.Guests.SequenceEqual(Enumerable.Range(0,p.Times.Count).Select(i=>Guests[i%2])),"plan");
                var key=p.Kind+":"+string.Join(",",p.Times)+":"+string.Join(",",p.Guests);
                if(expected.Count<day) expected.Add(key);
                else Check(expected[day-1]==key,"configuration");
                total+=Play(book,p,seats,cap).Length;
                log.WriteLine($"{seats},{cap},{day},{p.Kind},{p.Times.Count},{book.History.Last().Sales},{p.RegularBand},{p.PreferenceOverlap}");
            }
            Check(total==225,"volume");
        }
        return $"PASS {checks} checks, 3700 blocks, 21 boundary pairs, 180 days, 1350 visits, legacy 13780";
    }
}
