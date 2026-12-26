using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class InvestmentReviewChecks
{
    const Equipment W=Equipment.WaitingArea, C=Equipment.Comfort, S=Equipment.FifthSeat, R=Equipment.RestRoom;
    static readonly string[] Staff={"A","B","C","D","E"}, Guests={"one","two","three","four"};
    static int checks, reports;
    static void Check(bool condition,string name)
    {
        if(!condition) throw new Exception(name);
        checks++;
    }

    static ManualFloor Factory(uint seed,int seats,int cap)=>
        new ManualFloor(Staff,Guests,(s,g,i,n)=>new NormalPlaySessionV3(new[]{"talk"},i,true,n,
            (t,a,r)=>a==NormalPlayRulesV2.Match,(a,b,c,d)=>new NormalPlayAsset("mock","mock.png","mock","mock")),
            seed,seats,capacity:cap,interactions:new[]{"talk"});

    static void Review(IReadOnlyList<DailyResult> history,IReadOnlyList<ArrivalPlan> plans,int size)
    {
        int end=history.Count;
        foreach(int n in new[]{7,30})
        foreach(ArrivalKind? kind in new ArrivalKind?[]{null,ArrivalKind.Normal,ArrivalKind.Busy,
            ArrivalKind.Quiet,ArrivalKind.Early,ArrivalKind.Late})
        {
            var a=new BusinessAnalysis(history,plans,n,kind,size);
            bool Included(DailyResult d)=>kind==null || plans[d.Day-1].Kind==kind;
            var days=history.Where(d=>d.Day>end-n && Included(d)).ToArray();
            var prev=history.Where(d=>d.Day>end-2*n && d.Day<=end-n && Included(d)).ToArray();
            var visits=days.SelectMany(d=>d.Visits).ToArray();
            var p=a.Current;
            var u=p.Activity;
            Check(days.SequenceEqual(p.Days) && (a.Previous!=null)==(end>=2*n),"windows");
            Check(p.EquipmentCost==days.Sum(d=>d.Expenses-300-d.Costs.Personnel),"expense");
            Check(p.EquipmentCost==a.Investments.Values.Sum(x=>x.Current.Total),"component total");
            Check(u.UsedSeatSteps==visits.Sum(v=>v.OpenSeatSteps) &&
                u.AvailableSeatSteps==days.Sum(d=>20*d.Seats),"occupancy");
            Check(days.Length==0?u.Occupancy==null:u.Occupancy>=0 && u.Occupancy<=1,"range");
            Check(u.ThirdPlaceAdmissions==visits.Count(v=>v.QueuePositionAtArrival==3),"waiting");
            Check(u.ExtendedSeatings==visits.Count(v=>v.SeatedAt==v.Arrival+4),"comfort");
            Check(u.FifthSeatAssignments==visits.Count(v=>v.Seat==5),"seat");
            Check(u.TimedOutAfterSeatWait==visits.Count(v=>v.Status==VisitStatus.Timeout &&
                v.WaitReasons.HasFlag(WaitReason.NoSeat)),"wait pressure");
            int extra=0;
            foreach(var d in days.Where(x=>x.Costs.Has(R)))
            {
                if(d.RecoveredBeforeOpening && !d.Costs.Purchased.HasFlag(R)) extra+=20*d.Schedule.Shifts.Count;
                foreach(var shift in d.Schedule.Shifts.Values)
                    if(shift.Kind==ShiftKind.Off) extra+=Math.Clamp(shift.Fatigue-50,0,20);
            }
            Check(u.ExtraRecovery==extra,"rests");
            Check(p.NetPerElapsedDay==(days.Length==0?(double?)null:(double)p.Net/(days.Length+p.RecoveryDays)),"calendar");
            if(end>=2*n)
            {
                Check(prev.SequenceEqual(a.Previous.Days),"previous");
                Check(a.EquipmentCostChange==p.EquipmentCost-prev.Sum(d=>d.Costs.Purchase+d.Costs.Maintenance),"change");
                Check(a.OccupancyChange==u.Occupancy-a.Previous.Activity.Occupancy,"rate change");
            }
            else Check(a.EquipmentCostChange==null && a.OccupancyChange==null,"short history");
            foreach(var entry in a.Investments)
            {
                var item=entry.Key;
                var r=entry.Value;
                int? bought=history.SingleOrDefault(d=>d.Costs.Purchased.HasFlag(item))?.Day;
                Check(r.PurchaseDay==bought && r.HeldDays==(bought.HasValue?end-bought+1:0),"purchase day");
                Check(r.Current.OwnedDays==days.Count(d=>d.Day>=bought),"owned");
                Check(r.CostChange==r.Current.Total-r.Previous?.Total && r.UseChange==r.Current.Uses-r.Previous?.Uses,"delta");
                if(bought==null) { Check(r.LifetimeCost==0 && r.DailyNetChange==null,"not purchased"); continue; }
                var before=history.Where(d=>Included(d) && d.Day>=bought-n && d.Day<bought).ToArray();
                var after=history.Where(d=>Included(d) && d.Day>=bought && d.Day<bought+n).ToArray();
                Check(r.BeforeDays==before.Length && r.AfterDays==after.Length &&
                    r.BeforeDailyNet==before.Average(d=>(double?)d.Net) &&
                    r.AfterDailyNet==after.Average(d=>(double?)d.Net),"before after");
            }
            Check(a.Investments.Values.Sum(r=>r.LifetimeCost)==history.Sum(d=>d.Costs.Purchase+d.Costs.Maintenance),"lifetime");
            reports++;
        }
    }

    static void Sample(bool solo,string root)
    {
        var book=new DailyLedger(Staff,Staff.Take(solo?1:4),equipmentEnabled:true);
        var plans=new List<ArrivalPlan>();
        var block=new ArrivalBlock(42);
        for(int day=1;day<=60;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var m=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(m,Guests,book.History);
            plans.Add(p);
            var buy=solo?(day==9?R:Equipment.None):day switch
            {
                5=>W, 12=>C, 20=>S, 42=>R, _=>Equipment.None
            };
            var advice=StaffingAdvice.Create(book,StaffingPolicy.Forecast,4,p.Kind,Guests,m,buy,
                !solo && day==3?new[]{"E"}:null);
            var f=p.Open(advice.Schedule.Shifts.Keys,(s,g,i,n)=>new NormalPlaySessionV3(new[]{"talk"},i,true,n,
                (t,a,r)=>a==NormalPlayRulesV2.Match,(a,b,c,d)=>new NormalPlayAsset("mock","mock.png","mock","mock")),
                book.NextSeed,4,advice.Costs.Capacity,new[]{"talk"},(s,g)=>false);
            f.SetOpening(m,6);
            f.SetSchedule(advice.Schedule);
            book.Open(f,buy);
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"automatic");
            int simultaneous=0,used=0,third=0;
            while(!f.Finished)
            {
                int time=f.Time;
                var waiting=f.Queue.ToArray();
                Check(f.Advance(f.Revision),"advance");
                if(time>=20) continue;
                int busy=f.Visits.Count(v=>v.SeatedAt<=time && v.SeatedAt+v.History.Count>time);
                if(busy==5) simultaneous++;
                used+=busy;
                // Arrivals join after assignment, before the clock expires existing waits.
                int admitted=f.Visits.Count(v=>v.Arrival==time && v.Status!=VisitStatus.Full);
                if(admitted>0 && waiting.Count(v=>!v.SeatedAt.HasValue)+admitted==3) third++;
            }
            var d=book.Close(f);
            Check(d.FiveBusySteps==simultaneous && d.Visits.Sum(v=>v.OpenSeatSteps)==used,"live occupancy");
            Check(d.Visits.Count(v=>v.QueuePositionAtArrival==3)==third,"live third place");
            Review(book.History,plans,book.HiredOn.Count);
            if(!solo && day==60)
            {
                using var output=new StreamWriter(Path.Combine(root,"periods.csv"));
                output.WriteLine("Window,Steps,Capacity,FiveBusy,Third,Extended,Fifth,ExtraRecovery,Cost,Net");
                foreach(int n in new[]{7,30})
                {
                    var report=new BusinessAnalysis(book.History,plans,n,null,5);
                    var u=report.Current.Activity;
                    Check(report.Investments[S].Reference.MedianRecoveryDays==112 &&
                        report.Investments[C].Reference.MedianRecoveryDays==20,"study at purchase");
                    Check(report.Investments[R].Reference==null,"unknown scenario");
                    output.WriteLine($"{n},{u.UsedSeatSteps},{u.AvailableSeatSteps},{u.FiveBusySteps},{u.ThirdPlaceAdmissions},{u.ExtendedSeatings},{u.FifthSeatAssignments},{u.ExtraRecovery},{report.Current.EquipmentCost},{report.Current.Net}");
                }
            }
        }
    }

    static void Replay(string root)
    {
        var id=Guid.NewGuid();
        BusinessSave Load(bool create=false)=>new BusinessSave(root,StudioStorage.ResolveDataFile,
            new string('b',64),id,Factory,create,Guests,create?(uint?)42:null,
            create?Staff.Take(4):null,newEquipment:create);
        var b=Load(true);
        var initial=new BusinessAnalysis(b,7);
        Check(initial.Current.Activity.Occupancy==null && initial.Investments[S].Status==InvestmentStatus.RequiresFiveStaff &&
            initial.Investments[C].Status==InvestmentStatus.RequiresWaitingArea,"initial");
        Check(initial.Investments[W].Reference.Recovered==2 && initial.Investments[W].Reference.PositiveAt365==0,"loss");
        for(int day=1;day<=8;day++)
        {
            var buy=day==2?W:day==5?S|C:Equipment.None;
            var a=b.Suggest(StaffingPolicy.Forecast,4,buy,day==3?new[]{"E"}:null);
            b.SaveDraft(b.Generation,4,a.Schedule,buy);
            long gen=b.Generation;
            var bytes=File.ReadAllBytes(b.PathName);
            var preview=new BusinessAnalysis(b,7);
            Check(preview.Current.Days.Count==day-1 && gen==b.Generation &&
                bytes.SequenceEqual(File.ReadAllBytes(b.PathName)),"read only");
            b.OpenDraft(gen);
            Check(new BusinessAnalysis(b,7).Current.Days.Count==day-1,"serving excluded");
            var f=b.Floor;
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
            while(!f.Finished) Check(f.Advance(f.Revision),"step");
            b.Close(b.Generation);
            b.PrepareNext(b.Generation);
        }
        string Snapshot(BusinessSave x)
        {
            var a=new BusinessAnalysis(x,7);
            var u=a.Current.Activity;
            Check(a.Investments[C].Reference==null && a.Investments[S].Reference==null,"no bundle estimate");
            return $"{u.UsedSeatSteps}/{u.AvailableSeatSteps}/{u.FiveBusySteps}/{u.ExtendedSeatings}/{u.ThirdPlaceAdmissions}/"+
                string.Join(",",a.Investments.Values.Select(r=>$"{r.PurchaseDay}/{r.LifetimeCost}/{r.Current.Uses}"));
        }
        Check(Snapshot(b)==Snapshot(Load()),"restored");
        // Deliberately put one guest at seat 5. This alone is not five-way concurrency.
        var plan=b.Suggest(StaffingPolicy.Sales,4).Schedule;
        b.Open(b.Generation,4,schedule:plan);
        var live=b.Floor;
        Check(live.Advance(live.Revision),"manual arrival");
        var visitId=live.Queue.First().Id;
        var advice=live.Recommend(visitId);
        Check(live.Seat(live.Revision,visitId,5,advice.Employee,advice.Initial),"manual fifth");
        Check(live.ConfirmEnd(live.Revision,visitId) && live.Settle(live.Revision,visitId)!=null,"zero-step cancel");
        while(!live.Finished) Check(live.Advance(live.Revision,true),"defer");
        var posted=b.Close(b.Generation);
        var single=new EquipmentPeriod(new[]{posted});
        Check(single.Occupancy==0 && single.FifthSeatAssignments==1 &&
            single.FifthSeatCompletions==0 && single.FiveBusySteps==0,"assignment versus usage");
        Check(Snapshot(b)==Snapshot(Load()),"manual replay");
    }

    public static string Run(string root)
    {
        Sample(false,root);
        Sample(true,root);
        using var refs=new StreamWriter(Path.Combine(root,"references.csv"));
        refs.WriteLine("size,order,positive,paid,median,net365");
        foreach(var item in new[]{W,C,S,R})
        foreach(int size in new[]{1,2,3,4,5})
        for(int prior=0;prior<16;prior++)
        {
            var r=InvestmentReference.Find(item,size,(Equipment)prior);
            if(r!=null) refs.WriteLine(FormattableString.Invariant($"{size},{r.Order},{r.PositiveAt365},{r.Recovered},{r.MedianRecoveryDays},{r.MeanNetDifference365}"));
        }
        Replay(root);
        return $"PASS {checks} checks, {reports} period comparisons, 120 operating days and format 6 replay";
    }
}
