using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class ReturnChecks
{
    private static int checks;
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        checks++;
    }

    private static readonly string[] staff = { "A","B","C","D" };
    private static readonly string[] types = { "talk" };
    private static NormalPlaySessionV3 Start(string s,string g,string i,uint n) =>
        new NormalPlaySessionV3(types,i,true,2u,(a,b,c)=>true,
            (a,b,c,d)=>new NormalPlayAsset("mock","mock.png","台詞","描写"));
    private static OpeningConditions Morning(DailyLedger b) =>
        new OpeningConditions(new ServiceRecords(b.History,b.History.Count));

    private static DailyResult Serve(DailyLedger b, ManualFloor f, OpeningConditions m)
    {
        f.SetOpening(m,4);
        b.Open(f);
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
        for(int i=0;!f.Finished && i<60;i++) Check(f.Advance(f.Revision),f.Error);
        return b.Close(f);
    }

    private static DailyLedger History()
    {
        var b=new DailyLedger();
        foreach(int weight in new[]{10,12,12,15,16})
        {
            var m=Morning(b);
            Check(new ReturnSelection(1,m,b.History).Weight("X")==weight,"weight "+weight);
            if(weight==16) break;
            var f=new ManualFloor(staff,new[]{"X"},Start,b.NextSeed,4,
                schedule:new[]{0,11},interactions:types);
            var result=Serve(b,f,m);
            Check(result.Visits.All(v=>v.Satisfaction>=70),"satisfaction");
        }
        return b;
    }

    private static void Validate(ArrivalPlan p, string[] ids, OpeningConditions m)
    {
        bool mixed=ids.Any(g=>m.Preferred(g)==null) && ids.Any(g=>m.Preferred(g)!=null);
        Check(!mixed || m.Preferred(p.Guests[0])==null,"first");
        Check(p.Guests.All(ids.Contains) && p.Guests.Count==p.Times.Count,"roster");
        Check(ids.Length==1 || !p.Guests.Skip(2).Where((g,i)=>g==p.Guests[i] && g==p.Guests[i+1]).Any(),"third");
    }

    private static void Compare(string root, DailyLedger b)
    {
        var m=Morning(b);
        using var csv=new StreamWriter(Path.Combine(root,"comparison.csv"));
        csv.WriteLine("Roster,Weighted,Visits,Regular,NonRegularDays,OverlapDays");
        foreach(int size in new[]{2,4,8})
        {
            var ids=Enumerable.Range(1,size-1).Select(i=>"Y"+i).Prepend("X").ToArray();
            int baseline=0;
            foreach(bool weighted in new[]{false,true})
            {
                int regular=0,total=0,overlap=0,other=0;
                for(uint seed=1;seed<=1000;seed++)
                {
                    var block=new ArrivalBlock(seed);
                    var p=block.Plan(m,ids,b.History,weighted);
                    Validate(p,ids,m);
                    var control=block.Plan(m,ids,b.History,false);
                    Check(p.Times.SequenceEqual(control.Times) && p.Kind==control.Kind,"times");
                    Check(p.Guests.SequenceEqual(block.Plan(m,ids,b.History,weighted).Guests),"stable");
                    regular+=p.Guests.Count(g=>g=="X");
                    total+=p.Guests.Count;
                    if(p.PreferenceOverlap) overlap++;
                    if(p.Guests.Any(g=>g!="X")) other++;
                }
                csv.WriteLine($"{size},{weighted},{total},{regular},{other},{overlap}");
                if(!weighted) baseline=regular;
                else Check(regular>baseline && (regular-baseline)*10<=total,"share "+size+" "+regular+"/"+baseline+" of "+total);
            }
        }
    }

    private static void Expiry(DailyLedger b)
    {
        for(int i=0;i<=7;i++)
        {
            var m=Morning(b);
            var selection=new ReturnSelection(1,m,b.History);
            Check(selection.Weight("X")==(i<7 ? 16 : 13),"window");
            Check(selection.Weight("unknown")==10,"unknown");
            if(i==7) break;
            Serve(b,new ManualFloor(staff,new[]{"X"},Start,b.NextSeed,4,
                schedule:Array.Empty<int>(),interactions:types),m);
        }
    }

    private static void Series(string root)
    {
        using var csv=new StreamWriter(Path.Combine(root,"series.csv"));
        csv.WriteLine("Roster,Weighted,Visits,Completed,MixedDays,NonRegularMixedDays,Requests,Met,AllRegularDays,MixedVisits,MixedRegular");
        foreach(int size in new[]{1,2,4,8})
        foreach(bool weighted in new[]{false,true})
        {
            var ids=Enumerable.Range(1,size).Select(i=>"G"+i).ToArray();
            int visits=0,completed=0,mixed=0,other=0,requests=0,met=0,all=0,mixedVisits=0,mixedRegular=0;
            for(uint seed=1;seed<=10;seed++)
            {
                var b=new DailyLedger();
                var block=new ArrivalBlock(seed);
                for(int day=1;day<=30;day++)
                {
                    if(day>block.FirstDay+9) block=block.Next();
                    var m=Morning(b);
                    var p=block.Plan(m,ids,b.History,weighted);
                    Validate(p,ids,m);
                    int count=ids.Count(g=>m.Preferred(g)!=null);
                    if(count==size) all++;
                    else if(count>0)
                    {
                        mixed++;
                        mixedVisits+=p.Guests.Count;
                        mixedRegular+=p.Guests.Count(g=>m.Preferred(g)!=null);
                        if(p.Guests.Any(g=>m.Preferred(g)==null)) other++;
                    }
                    var d=Serve(b,p.Open(staff,Start,b.NextSeed,4,2,types,(s,g)=>true),m);
                    Check(d.Visits.Select(v=>v.Guest).SequenceEqual(p.Guests),"actual");
                    visits+=d.Visits.Count;
                    completed+=d.Count(VisitStatus.Completed);
                }
                var records=new ServiceRecords(b.History,30);
                requests+=records.PreferenceRequests;
                met+=records.PreferencesMet;
            }
            Check(visits==2250 && mixed==other && all>0 && requests>0 && met<=requests,"series");
            csv.WriteLine($"{size},{weighted},{visits},{completed},{mixed},{other},{requests},{met},{all},{mixedVisits},{mixedRegular}");
        }
    }

    public static string Run(string root)
    {
        var b=History();
        Compare(root,b);
        Expiry(b);
        Series(root);
        return $"PASS {checks} checks, 6000 fixed-history plans, 2400 days, 18000 visits";
    }
}
