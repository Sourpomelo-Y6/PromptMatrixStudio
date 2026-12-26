using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class EquipmentFloorChecks
{
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};

    static void Trial(StreamWriter output,uint seed,int size,string assets, string order)
    {
        bool Match(string s,string g)=>g=="match" || s=="staff2";

        bool Available(string t,string a,string r)=>assets switch
        {
            "Standard"=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
            "Single"=>t=="A",
            "MatchOnly"=>t=="A" && a==NormalPlayRulesV2.Match,
            _=>throw new ArgumentException()
        };
        NormalPlaySessionV3 Start(string s,string g,string i,uint n)=>new NormalPlaySessionV3(
            Types,i,Match(s,g),n,Available,(a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","台詞","描写"));
        var book=new DailyLedger(Staff.Take(size),Staff.Take(Math.Min(size,4)),equipmentEnabled:true);
        var block=new ArrivalBlock(seed);
        int index=0;
        for(int day=1;day<=365;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var m=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(m,Guests,book.History);
            char code=index<order.Length?order[index]:'-';
            Equipment buy=code switch
            {
                'W'=>Equipment.WaitingArea, 'C'=>Equipment.Comfort,
                'S'=>Equipment.FifthSeat, 'R'=>Equipment.RestRoom, _=>Equipment.None
            };
            var advice=StaffingAdvice.Create(book,StaffingPolicy.Forecast,4,p.Kind,Guests,m,buy,
                code=='H'?new[]{"staff5"}:null);
            if(advice.Shortfall>0)
            {
                code='-';
                buy=Equipment.None;
                advice=StaffingAdvice.Create(book,StaffingPolicy.Forecast,4,p.Kind,Guests,m);
            }
            if(code!='-') index++;
            var f=p.Open(advice.Schedule.Shifts.Keys,Start,book.NextSeed,4,advice.Costs.Capacity,Types,Match);
            f.SetOpening(m,5);
            f.SetSchedule(advice.Schedule);
            book.Open(f,buy);
            Check(f.SeatCount==(order.Substring(0,index).Contains('S')?5:4),"seats");
            Check(f.WaitingPatience==(order.Substring(0,index).Contains('C')?5:4),"patience");
            Check(advice.EarlyCount<=4 || p.Kind==ArrivalKind.Busy && f.SeatCount==5,"staff");
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
            for(int step=0;!f.Finished && step<60;step++)
                if(!f.Advance(f.Revision)) throw new Exception(f.Error);
            var d=book.Close(f);
            Check(d.Expenses==advice.Costs.Total && d.Closing>=0,"cost");
            output.WriteLine($"{seed},{assets},{size},{order},{day},{code},{book.Balance},{d.Sales},{d.Costs.Wages},{d.Expenses},{f.Completed},{d.Count(VisitStatus.Timeout)},{d.Count(VisitStatus.Full)},{d.Count(VisitStatus.Closing)},{(d.RecoveredBeforeOpening?1:0)}");
        }
        Check(index==order.Length && book.Balance==2500+book.TotalNet,"annual");
    }

    static int checks;
    static void Check(bool condition,string label)
    {
        if(!condition) throw new Exception(label);
        checks++;
    }

    static OpeningConditions Morning(DailyLedger b) =>
        new OpeningConditions(new ServiceRecords(b.History,b.NextDay-1));

    static ManualFloor StartDay(DailyLedger b,WorkSchedule plan,Equipment buy,int[] times,
        ServiceMode mode=ServiceMode.Automatic,bool missing=false)
    {
        var q=b.Quote(plan,buy);
        var f=new ManualFloor(plan.Shifts.Keys,Guests,
            (s,g,i,n)=>new NormalPlaySessionV3(Types,i,true,n,
                (t,a,r)=>!missing && t=="A" && a==NormalPlayRulesV2.Match,
                (a,c,d,e)=>new NormalPlayAsset("mock","mock.png","mock","mock")),
            b.NextSeed,4,capacity:q.Capacity,schedule:times,interactions:Types);
        f.SetOpening(Morning(b),5);
        f.SetSchedule(plan);
        Check(f.SeatCount==4 && f.WaitingPatience==4,"base");
        b.Open(f,buy);
        if(mode!=ServiceMode.Manual) Check(f.ChangeMode(f.Revision,mode),"mode");
        return f;
    }

    static DailyResult Finish(DailyLedger b,ManualFloor f)
    {
        for(int i=0;i<60 && !f.Finished;i++)
        {
            while(f.CanSeat)
            {
                var v=f.Queue.First();
                var advice=f.Recommend(v.Id);
                int seat=Enumerable.Range(1,f.SeatCount).First(n=>f.Occupied.All(x=>x.Seat!=n));
                Check(f.Seat(f.Revision,v.Id,seat,advice.Employee,advice.Initial),"seat");
            }
            if(f.Mode==ServiceMode.Manual)
                foreach(var v in f.Occupied)
                    Check(f.Reserve(f.Revision,v.Id,NormalPlayRulesV2.Match),"reserve");
            Check(f.Advance(f.Revision),"advance "+f.Error);
            if(f.Mode==ServiceMode.Manual)
                foreach(var v in f.Occupied.ToArray())
                {
                    Check(f.Read(f.Revision,v.Id),"read");
                    if(v.Phase==PlayPhaseV3.Finished) Check(f.Settle(f.Revision,v.Id)!=null,"settle");
                }
        }
        Check(f.Finished,"finished");
        return b.Close(f);
    }

    static void Modes(ServiceMode mode)
    {
        var b=new DailyLedger(Staff,Staff.Take(4),1,true);
        const Equipment both=Equipment.Comfort|Equipment.FifthSeat;
        StaffingAdvice Advice(StaffingPolicy policy,ArrivalKind kind,Equipment buy)=>
            StaffingAdvice.Create(b,policy,4,kind,Guests,Morning(b),buy,
                b.NextDay==1?new[]{Staff[4]}:null);
        for(int i=0;i<2;i++)
        {
            var buy=i==0?Equipment.WaitingArea:Equipment.None;
            var a=Advice(StaffingPolicy.Forecast,ArrivalKind.Busy,buy);
            Check(a.EarlyCount==4,"four before purchase");
            Finish(b,StartDay(b,a.Schedule,buy,null));
        }
        foreach(ArrivalKind kind in Enum.GetValues(typeof(ArrivalKind)))
        {
            var a=Advice(StaffingPolicy.Forecast,kind,both);
            Check(kind==ArrivalKind.Busy?a.EarlyCount==5 && a.LateCount==5:
                a.EarlyCount<=4 && a.LateCount<=4,"forecast");
        }
        Check(Advice(StaffingPolicy.Sales,ArrivalKind.Busy,both).EarlyCount==4,"other policy");
        var busy=Advice(StaffingPolicy.Forecast,ArrivalKind.Busy,both);
        Check(b.Owned==Equipment.WaitingArea && busy.Costs.Purchase==4800,"preview");
        var f=StartDay(b,busy.Schedule,both,new[]{0,0,0,1,1,1},mode);
        Check(f.SeatCount==5 && f.WaitingPatience==5,"opening");
        var day=Finish(b,f);
        Check(day.Seats==5 && f.Visits[4].Seat==5 && day.Count(VisitStatus.Completed)==5 &&
            f.Visits[5].Status==VisitStatus.Timeout,"five simultaneous");
        var late=Advice(StaffingPolicy.Forecast,ArrivalKind.Normal,Equipment.None)
            .Edit(Staff.ToDictionary(id=>id,id=>ShiftKind.Late));
        f=StartDay(b,late,Equipment.None,new[]{3,4},mode);
        Finish(b,f);
        Check(f.Visits[0].Status==VisitStatus.Timeout && f.Visits[1].SeatedAt==8,"changeover");
        var next=Advice(StaffingPolicy.Forecast,ArrivalKind.Normal,Equipment.None);
        f=StartDay(b,next.Schedule,Equipment.None,new[]{0,15,16},mode,true);
        day=Finish(b,f);
        Check(day.Count(VisitStatus.Timeout)==2 && day.Count(VisitStatus.Closing)==1 &&
            day.Visits[0].WaitReasons==WaitReason.NoInteraction,"missing and closing");
    }

    static void Recovery()
    {
        var b=new DailyLedger(Staff.Take(1),Staff.Take(1),equipmentEnabled:true);
        int recoveries=0;
        for(int day=1;day<=25 && recoveries<2;day++)
        {
            bool rest=b.History.LastOrDefault()?.NextFatigue[Staff[0]]==100;
            var buy=rest && recoveries==0?Equipment.RestRoom:Equipment.None;
            var advice=StaffingAdvice.Create(b,StaffingPolicy.Forecast,4,ArrivalKind.Normal,Guests,Morning(b),buy);
            if(rest) Check(advice.Schedule.Shifts[Staff[0]].Fatigue==(recoveries++==0?50:30),"morning");
            var result=Finish(b,StartDay(b,advice.Schedule,buy,new[]{0,11}));
            Check(result.RecoveredBeforeOpening==rest,"recovery");
        }
        Check(recoveries==2,"repeated recovery");
        var off=new EmployeeShift(ShiftKind.Off,100);
        Check(off.NextFatigue(0,0,true)==30 && off.NextFatigue(0,0)==50,"off");
        Check(new EmployeeShift(ShiftKind.Off,65).NextFatigue(0,0,true)==0,"clamp");
        Check(new WorkSchedule(Staff.ToDictionary(id=>id,id=>off)).RecoverWithoutOpening(true)
            .Values.All(x=>x==30),"all");
    }

    public static string Run(string root,bool year)
    {
        foreach(ServiceMode mode in Enum.GetValues(typeof(ServiceMode))) Modes(mode);
        Recovery();
        if(year)
        {
            using var output=new StreamWriter(Path.Combine(root,"days.csv"));
            output.WriteLine("seed,assets,size,order,day,buy,cash,sales,wages,cost,done,timeout,full,closing,recovery");
            foreach(string assets in new[]{"Standard","Single","MatchOnly"})
            foreach(uint seed in new uint[]{1,42,99})
            foreach(int size in new[]{1,2,4,5})
            {
                var orders=size==5?new[]{"H","HS","HWC","HWCS","HWSC","HR","WHC","HWSCR"}:
                    new[]{"","R","WC"};
                foreach(string order in orders) Trial(output,seed,size,assets,order);
                output.Flush();
            }
        }
        return $"PASS {checks} checks";
    }
}
