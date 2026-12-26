using System;
using System.Linq;
using PromptMatrixGame.Rules;

public static class EquipmentLedgerChecks
{
    const Equipment W=Equipment.WaitingArea, C=Equipment.Comfort, S=Equipment.FifthSeat, R=Equipment.RestRoom;
    static readonly string[] Staff={"a","b","c","d","e"};
    static int checks;

    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception(label);
        checks++;
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch(InvalidOperationException) { checks++; return; }
        catch(ArgumentOutOfRangeException) { checks++; return; }
        throw new Exception("accepted invalid purchase");
    }

    static WorkSchedule Plan(DailyLedger book,int size,bool early=false)
    {
        var previous=book.History.LastOrDefault()?.NextFatigue;
        return new WorkSchedule(Staff.Take(size).ToDictionary(id=>id,id=>
            new EmployeeShift(early?(id=="a"?ShiftKind.Early:ShiftKind.Off):ShiftKind.FullDay,
                previous!=null && previous.TryGetValue(id,out int fatigue)?fatigue:0)));
    }

    static ManualFloor Floor(DailyLedger book,WorkSchedule plan,int capacity,bool sales=false)
    {
        var types=new[]{"A"};
        var f=new ManualFloor(plan.Shifts.Keys,new[]{"guest"},
            (s,g,i,n)=>new NormalPlaySessionV3(types,i,true,n,(t,a,r)=>a==NormalPlayRulesV2.Match,
                (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","mock","mock")),
            book.NextSeed,4,capacity:capacity,schedule:sales?null:Array.Empty<int>(),interactions:types);
        f.SetOpening(new OpeningConditions(new ServiceRecords(book.History,book.NextDay-1)),5);
        f.SetSchedule(plan);
        return f;
    }

    static void Finish(ManualFloor f)
    {
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
        for(int i=0;!f.Finished && i<60;i++) Check(f.Advance(f.Revision),"advance");
        Check(f.Finished,"finish");
    }

    static void Prices()
    {
        // Independent price table, including every ownership and purchase mask.
        int[] price={500,1800,3000,800}, fee={50,20,20,5};
        int Sum(int mask,int[] rates)=>Enumerable.Range(0,4).Where(i=>(mask&(1<<i))!=0).Sum(i=>rates[i]);
        for(int owned=0;owned<16;owned++)
        {
            if((owned&3)==2) continue;
            for(int buy=0;buy<16;buy++)
            {
                DailyCosts Quote()=>new DailyCosts((Equipment)owned,(Equipment)buy,null,0,5);
                if((owned&buy)!=0 || ((buy&2)!=0 && (owned&1)==0)) { Reject(()=>Quote()); continue; }
                var q=Quote();
                Check(q.Purchase==Sum(buy,price) && q.Maintenance==Sum(owned|buy,fee) &&
                    q.Capacity==(((owned|buy)&1)==1?3:2) && (int)q.Owned==(owned|buy) &&
                    (int)q.Purchased==buy,"price mask");
            }
        }
    }

    static void Funding()
    {
        foreach(int hire in new[]{1235,1236})
        {
            var b=new DailyLedger(Staff,Staff.Take(1),hire,true);
            var plan=Plan(b,2,true);
            var q=b.Quote(plan,R);
            Check(q.Total==1265+hire && q.Shortfall(b.Balance)==hire-1235 && q.Capacity==2,"funds");
            Check(b.Quote(plan).Maintenance==0 && b.Owned==0 && b.HiredOn.Count==1,"cancel");
            var f=Floor(b,plan,2);
            Reject(()=>b.Open(f,R,true));
            if(hire==1236)
            {
                Reject(()=>b.Open(f,R));
                Check(b.Owned==0 && b.HiredOn.Count==1 && b.Balance==2500 && f.Revision==0,"one short");
                continue;
            }
            b.Open(f,R);
            Check(!b.OwnsWaitingArea && b.Owned==R && b.HiredOn.Count==2 && b.Balance==2500,"open");
            Reject(()=>b.Open(f,R));
            Finish(f);
            Reject(()=>b.Close(f,d=>throw new InvalidOperationException("mock storage")));
            Check(b.History.Count==0 && b.Balance==2500 && b.Owned==R,"save failed");
            int writes=0;
            var result=b.Close(f,d=>{ writes++; Reject(()=>b.Close(f)); });
            Check(b.Close(f,d=>writes++)==result && writes==1 && b.Balance==0 && b.History.Count==1,"retry once");
            var next=Plan(b,2,true);
            Check(b.CanDefer(next) && b.Quote(next).Total==465,"maintenance on credit");
            var credit=Floor(b,next,2);
            Reject(()=>b.Open(credit,false,false));
            Reject(()=>b.Open(Floor(b,next,3),W,true));
            b.Open(credit,defer:true);
            Finish(credit);
            Check(b.Close(credit).Closing==-465 && b.CurrentCosts.Purchase==0,"credit close");
        }
    }

    static void Business()
    {
        var legacy=new DailyLedger(Staff,Staff.Take(4));
        Reject(()=>legacy.Quote(Plan(legacy,4),R));
        Reject(()=>legacy.Open(Floor(legacy,Plan(legacy,4),2),R));
        var old=new DailyLedger();
        var oldFloor=Floor(legacy,Plan(legacy,4),3);
        Reject(()=>old.Open(oldFloor,R));
        Check(old.Quote(true).Total==850 && old.Owned==0,"legacy quote");
        var combined=new DailyLedger(Staff,Staff.Take(1),685,true);
        var comboPlan=Plan(combined,2,true);
        var comboFloor=Floor(combined,comboPlan,3);
        Reject(()=>combined.Open(comboFloor,W|C|R));
        Check(combined.HiredOn.Count==1 && combined.Owned==0,"failed bundle");
        combined.Open(comboFloor,W|R);
        Finish(comboFloor);
        var bundle=combined.Close(comboFloor);
        Check(bundle.Closing==0 && bundle.Costs.Hiring==685 && bundle.Costs.Purchase==1300 &&
            bundle.Costs.Maintenance==55 && combined.Owned==(W|R),"hire and two purchases");
        var b=new DailyLedger(Staff,Staff.Take(4),equipmentEnabled:true);
        var first=Plan(b,4);
        Reject(()=>b.Quote(first,(Equipment)16));
        Reject(()=>b.Quote(first,W|C));
        Reject(()=>b.Quote(first,S));
        Reject(()=>b.Open(Floor(b,first,2),W));
        Check(b.Balance==2500 && b.Owned==0,"invalid capacity");
        var f=Floor(b,first,3,true);
        b.Open(f,true);
        Finish(f);
        b.Close(f);
        var hire=Plan(b,5);
        Reject(()=>b.Quote(hire,S));
        Reject(()=>b.Open(Floor(b,hire,3),S));
        Check(b.Owned==W && b.HiredOn.Count==4,"same-day hire");
        f=Floor(b,hire,3,true);
        b.Open(f);
        Finish(f);
        b.Close(f);
        for(int i=0;i<4 && b.Balance<7500;i++)
        {
            f=Floor(b,Plan(b,5),3,true);
            b.Open(f);
            Finish(f);
            b.Close(f);
        }
        var plan=Plan(b,5);
        var q=b.Quote(plan,C|S|R);
        Check(q.Purchase==5600 && q.Maintenance==95 && q.Total==7145 && b.Owned==W,"combined");
        f=Floor(b,plan,3,true);
        b.Open(f,C|S|R);
        Finish(f);
        var posted=b.Close(f);
        Check(posted.Costs.Owned==(W|C|S|R) && b.History[0].Costs.Owned==W,"immutable");
        var next=Plan(b,5);
        foreach(var item in new[]{W,C,S,R,S|R}) Reject(()=>b.Quote(next,item));
        Check(b.Quote(next).Maintenance==95 && b.Quote(next).Purchase==0,"upkeep");
        f=Floor(b,next,3);
        b.Open(f);
        Finish(f);
        b.Close(f);
        var period=new BusinessAnalysis(b.History,Array.Empty<ArrivalPlan>(),7).Current;
        Check(period.Purchases==6100 && period.Maintenance==50*b.History.Count+90 &&
            period.Expenses==b.TotalExpenses && b.Balance==2500+b.TotalNet,"analysis");
    }

    public static string Run(string root)
    {
        Prices();
        Funding();
        Business();
        return $"PASS {checks} equipment ledger checks";
    }
}
