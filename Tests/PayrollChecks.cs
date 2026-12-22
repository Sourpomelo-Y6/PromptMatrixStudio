using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class PayrollChecks
{
    private static readonly string[] Types={"A","B","C","D"};
    private static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    private static readonly string[] Guests={"match","other","third","fourth"};
    private static bool Match(string s,string g)=>g=="match" || s=="staff2";
    private static NormalPlaySessionV3 Start(string s,string g,string i,uint n)=>
        new NormalPlaySessionV3(Types,i,Match(s,g),n,
            (t,a,r)=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
            (a,b,c,d)=>new NormalPlayAsset($"{a}-{b}-{c}-{d%3+1}","mock.png","台詞","描写"));


    private static int checks;
    private static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { checks++; return; }
        catch (ArgumentException) { checks++; return; }
        throw new Exception("invalid operation accepted");
    }

    private static WorkSchedule Plan(DailyLedger book, string[] ids, params ShiftKind[] shifts)
    {
        var last=book.History.LastOrDefault()?.NextFatigue;
        bool recover=last!=null && last.Values.All(x=>x==100) && last.Count==ids.Length;
        return new WorkSchedule(ids.Select((id,i)=>new KeyValuePair<string,EmployeeShift>(id,
            new EmployeeShift(i<shifts.Length?shifts[i]:ShiftKind.Off,
                last!=null && last.TryGetValue(id,out int x)?(recover?50:x):0))));
    }

    private static ManualFloor Empty(DailyLedger book,WorkSchedule plan,int capacity=2)
    {
        var f=new ManualFloor(plan.Shifts.Keys,Guests,Start,book.NextSeed,4,capacity:capacity,
            schedule:Array.Empty<int>(),interactions:Types);
        f.SetOpening(new OpeningConditions(new ServiceRecords(book.History,book.NextDay-1)),4);
        f.SetSchedule(plan);
        return f;
    }

    private static DailyResult Close(DailyLedger book,ManualFloor f)
    {
        long balance=book.Balance;
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
        for(int t=0;t<60 && !f.Finished;t++) Check(f.Advance(f.Revision),"advance");
        Check(f.Finished && book.Balance==balance,"no prepayment");
        var result=book.Close(f);
        Check(book.Close(f)==result && book.Balance==balance+result.Sales-result.Expenses,"once");
        return result;
    }

    private static void Boundaries()
    {
        const ShiftKind full=ShiftKind.FullDay, early=ShiftKind.Early;
        var package=new ManualFloor(Staff,Guests,(id,g,t,n)=>
            id==Staff[4]?throw new InvalidDataException():Start(id,g,t,n),2,interactions:Types);
        var four=Staff.Take(4).ToArray();
        Check(package.PlayableEmployees().SequenceEqual(four) && package.Revision==0,"playable only");
        var standard=new DailyLedger(package.PlayableEmployees(),four);
        Check(!standard.Candidates.Any() && standard.HirePrice==3000,"default");
        Reject(()=>standard.Quote(Plan(standard,Staff,full)));
        var exact=new DailyLedger(Staff,four,1250);
        var allFive=Plan(exact,Staff,full,full,full,full);
        var exactFloor=Empty(exact,allFive);
        exact.Open(exactFloor);
        Check(Close(exact,exactFloor).Closing==0,"exact funds");
        var combined=new DailyLedger(Staff,four,1000);
        var combinedFloor=Empty(combined,Plan(combined,Staff,early),3);
        combined.Open(combinedFloor,true);
        Check(Close(combined,combinedFloor).Expenses==2100 && combined.OwnsWaitingArea,"combined");
        Reject(()=>new DailyLedger(Staff,Staff));
        Reject(()=>new DailyLedger(Staff,Array.Empty<string>()));
        Reject(()=>new DailyLedger(Staff,new[]{"unknown"}));
        Reject(()=>new DailyLedger(Staff,new[]{"staff","staff"}));
        var book=new DailyLedger(Staff,four,1000);
        Check(book.Balance==2500 && book.Candidates.Single()==Staff[4],"initial");
        var plan=Plan(book,Staff,full,full,full,full);
        var both=book.Quote(plan,true);
        Check(both.Total==2800 && both.Shortfall(book.Balance)==300 && both.Wages==800 &&
            both.Retainers==150 && both.Hiring==1000 && both.Shortfall(2800)==0,"quote");
        Reject(()=>book.Open(Empty(book,plan,3),true));
        Reject(()=>book.Quote(Plan(book,Staff.Take(3).ToArray(),full)));
        Reject(()=>book.Quote(Plan(book,four.Append("missing").ToArray(),full)));
        Reject(()=>book.Quote(false));
        Check(book.Quote(Plan(book,four,full,full,full,full),true).Total==1770 &&
            book.HiredOn.Count==4 && book.Balance==2500,"cancel");
        var first=Empty(book,Plan(book,four,early,ShiftKind.Late));
        book.Open(first);
        Check(book.CurrentCosts.Wages==230 && book.CurrentCosts.Retainers==120,"half");
        Reject(()=>book.Open(first));
        var old=Close(book,first);
        Reject(()=>book.Quote(plan));
        var hire=Plan(book,Staff,early);
        var next=Empty(book,hire);
        book.Open(next);
        Check(book.Candidates.Count()==0 && book.HiredOn[Staff[4]]==2 && old.HiredOn.Count==4,"hire day");
        while(!next.Finished) Check(next.Advance(next.Revision),"empty");
        Reject(()=>book.Close(next,_=>throw new InvalidOperationException()));
        Check(book.Balance==1850 && book.History.Count==1,"failed posting");
        Check(book.Close(next).Expenses==1550 && book.Balance==300,"retry");
        for(int i=0;i<2;i++)
        {
            var minimum=Plan(book,Staff,early);
            Check(book.CanDefer(minimum) && book.Quote(minimum).Hiring==0,"defer");
            Reject(()=>book.Open(Empty(book,minimum)));
            Reject(()=>book.Open(Empty(book,minimum,3),true,true));
            Reject(()=>book.Open(Empty(book,Plan(book,Staff,full)),false,true));
            var f=Empty(book,minimum);
            book.Open(f,defer:true);
            Check(Close(book,f).Deferred,"deferred result");
        }
        Check(book.Balance==-800 && !book.CanDefer(Plan(book,Staff,early)),"streak limit");

        var many=Enumerable.Range(1,40).Select(i=>"employee"+i).ToArray();
        var large=new DailyLedger(many,many.Take(4),1);
        var all=Plan(large,many,full,full,full,full);
        var day=Empty(large,all);
        large.Open(day);
        Close(large,day);
        var min=Plan(large,many,early);
        day=Empty(large,min);
        large.Open(day,defer:true);
        Close(large,day);
        Check(large.Balance==-1436 && !large.CanDefer(Plan(large,many,early)),"debt limit");
    }

    private static WorkSchedule Forecast(DailyLedger book,bool hire,ArrivalKind kind)
    {
        var ids=Staff.Take(hire?5:book.HiredOn.Count).ToArray();
        var last=book.History.LastOrDefault()?.NextFatigue;
        int Fatigue(string id)=>last!=null && last.TryGetValue(id,out int x)?x:0;
        var shifts=new ShiftKind[ids.Length];
        int k=0;
        foreach(int i in Enumerable.Range(0,ids.Length).OrderBy(i=>Fatigue(ids[i])))
        {
            if(k==4 || (k>=2 && (kind==ArrivalKind.Quiet || Fatigue(ids[i])>=60))) break;
            shifts[i]=k==3 && kind==ArrivalKind.Early?ShiftKind.Early:
                k==3 && kind==ArrivalKind.Late?ShiftKind.Late:ShiftKind.FullDay;
            k++;
        }
        return Plan(book,ids,shifts);
    }

    private static void Compare(StreamWriter log,uint seed,int price,string policy)
    {
        var book=new DailyLedger(Staff,Staff.Take(4),price);
        var block=new ArrivalBlock(seed);
        var plans=new List<ArrivalPlan>();
        int hired=0,bought=0;
        for(int d=1;d<=30;d++)
        {
            if(d==block.FirstDay+10) block=block.Next();
            var morning=new OpeningConditions(new ServiceRecords(book.History,d-1));
            var p=block.Plan(morning,Guests,book.History);
            plans.Add(p);
            bool hire=hired==0 && (policy=="Hire" || policy=="HireFirst" || (policy=="WaitFirst" && bought>0));
            bool buy=bought==0 && (policy=="Wait" || policy=="WaitFirst" || (policy=="HireFirst" && hired>0));
            var plan=Forecast(book,hire,p.Kind);
            if(book.Quote(plan,buy).Shortfall(book.Balance)>0)
            {
                buy=hire=false;
                plan=Forecast(book,false,p.Kind);
            }
            var q=book.Quote(plan,buy);
            var f=p.Open(plan.Shifts.Keys,Start,book.NextSeed,4,q.Capacity,Types,Match);
            f.SetOpening(morning,4);
            f.SetSchedule(plan);
            book.Open(f,buy);
            var r=Close(book,f);
            if(hire) hired=d;
            if(buy) bought=d;
            Check(r.Costs.Hiring==(hire?price:0) && r.Expenses==q.Total && r.HiredOn.Count==(hired>0?5:4),"investment");
            if(d==5 || d==30)
            {
                var summary=new BusinessAnalysis(book.History,plans,30).Current;
                Check(summary.Net==book.TotalNet && summary.Expenses==book.TotalExpenses &&
                    summary.Personnel==book.History.Sum(x=>x.Costs.Personnel),"analysis");
                log.WriteLine($"{seed},{policy},{price},{d},{hired},{bought},{summary.Sales},{summary.Personnel},{summary.Net},{summary.Completed},{summary.Met},{summary.Requests}");
            }
        }
        Check(book.History.Sum(d=>d.Visits.Count)==225,"visits");
    }

    public static string Run(string root)
    {
        checks=0;
        Boundaries();
        using var log=new StreamWriter(Path.Combine(root,"prices.csv"));
        log.WriteLine("Seed,Policy,Price,Days,HireDay,WaitDay,Sales,Personnel,Net,Completed,Met,Requests");
        for(uint seed=1;seed<=10;seed++)
        {
            Compare(log,seed,1000,"None");
            Compare(log,seed,1000,"Wait");
            foreach(int price in new[]{1000,3000,5000})
            foreach(string policy in new[]{"Hire","HireFirst","WaitFirst"})
                Compare(log,seed,price,policy);
        }
        return $"PASS {checks} checks, 110 businesses, 3300 days, 24750 visits";
    }
}
