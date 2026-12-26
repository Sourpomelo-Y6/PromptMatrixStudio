using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class TrainingFloorChecks
{
    static int checks;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        checks++;
    }

    static ManualFloor Floor(string[] ids, Func<bool> fail)
    {
        string[] types={"A","B"};
        NormalPlaySessionV3 Start(string s,string g,string i,uint seed) =>
            new NormalPlaySessionV3(types,i,true,seed,(t,a,r)=>true,
                (a,b,c,d)=>fail()?throw new IOException("mock failure"):
                    new NormalPlayAsset(a+b+c+d,"mock.png","line","description"));
        var f=new ManualFloor(ids,new[]{"guest"},Start,2,schedule:new[]{0},interactions:types);
        f.SetOpening(new OpeningConditions(new ServiceRecords(Array.Empty<DailyResult>(),0)),5);
        f.SetSchedule(new WorkSchedule(ids.ToDictionary(id=>id,id=>new EmployeeShift(ShiftKind.FullDay,0))));
        return f;
    }

    public static string Run()
    {
        checks=0;
        var ids=new[]{"a","b","c"};
        var book=new DailyLedger(ids,ids.Take(2),trainingEnabled:true);
        var floor=Floor(ids.Take(2).ToArray(),()=>false);
        var changes=new Dictionary<string,TrainingPolicy>{{"a",TrainingPolicy.Service},{"c",TrainingPolicy.Speed}};
        try { book.Open(floor,Equipment.None,policies:changes); throw new Exception("unhired"); }
        catch (ArgumentException) { Check(!floor.UsesTraining && book.HiredOn.Count==2,"reject draft"); }
        changes.Remove("c");
        changes.Add("b",TrainingPolicy.Stamina);
        book.Open(floor,Equipment.None,policies:changes);
        changes.Clear();
        Check(book.TrainingOf("a").Policy==TrainingPolicy.Service &&
              book.TrainingOf("b").Policy==TrainingPolicy.Stamina &&
              book.TrainingOf("c").Talent==StaffTalent.Stamina,"freeze");
        Check(floor.ChangeMode(floor.Revision,ServiceMode.Automatic),"auto");
        while(!floor.Finished) Check(floor.Advance(floor.Revision),"advance");
        DailyResult failed=null;
        try { book.Close(floor,d=>{failed=d; throw new IOException();}); }
        catch(IOException) { }
        Check(failed!=null && book.History.Count==0 && book.TrainingOf("a").LastSettledDay==0,"failed close");
        var posted=book.Close(floor);
        Check(book.Close(floor)==posted && book.History.Count==1,"retry");
        foreach(string id in book.HiredOn.Keys)
        {
            var g=book.TrainingOf(id);
            Check(g==posted.NextTraining[id] && g.LastSettledDay==1 &&
                  g.Service.Points==failed.NextTraining[id].Service.Points,"publish");
        }

        // Seed one experienced employee one eligible step before a bonus action.
        var veteran=StaffGrowth.Candidates(ids)["a"];
        for(int day=1;day<=1000;day++) veteran=veteran.Settle(day,ShiftKind.FullDay,4,4);
        for(int i=0;i<9;i++) veteran=veteran.AccumulateSpeed(out _);
        Check(veteran.SpeedCredit==720,"setup");
        foreach(var mode in new[]{ServiceMode.Manual,ServiceMode.Automatic})
        {
            var f=Floor(new[]{"a"},()=>false);
            f.SetTraining(new Dictionary<string,StaffGrowth>{{"a",veteran}});
            Check(f.Advance(f.Revision),"arrival");
            var v=f.Visits.Single();
            Check(f.Seat(f.Revision,v.Id,1,"a","A"),"seat");
            if(mode==ServiceMode.Automatic)
                Check(f.ChangeMode(f.Revision,mode) && f.Intervene(f.Revision,v.Id),"intervene");
            Check(f.Reserve(f.Revision,v.Id,NormalPlayRulesV2.Direct) &&
                  f.Advance(f.Revision) && f.Read(f.Revision,v.Id),"manual action");
            Check(f.TrainingOf("a")==veteran && f.ExtraActions==0,"manual credit");
            Check(mode==ServiceMode.Manual ? f.ChangeMode(f.Revision,ServiceMode.Automatic) :
                f.Intervene(f.Revision,v.Id,false),"resume");
            Check(f.Advance(f.Revision) && f.ExtraActions==1 && f.TrainingOf("a").SpeedCredit==0,"bonus");
        }

        int loads=0;
        var retry=Floor(new[]{"a"},()=>++loads==2);
        retry.SetTraining(new Dictionary<string,StaffGrowth>{{"a",veteran}});
        Check(retry.ChangeMode(retry.Revision,ServiceMode.Automatic) && retry.Advance(retry.Revision),"start");
        long revision=retry.Revision;
        Check(!retry.Advance(revision) && loads==2 && retry.Revision==revision && retry.Time==1 &&
              retry.TrainingOf("a")==veteran && retry.ExtraActions==0 && retry.Visits.Single().Status==VisitStatus.Waiting,
              "second action rollback");
        Check(retry.Advance(revision) && retry.ExtraActions==1 && retry.Time==2 &&
              retry.TrainingOf("a").SpeedCredit==0 && retry.Visits.Single().OpenSeatSteps==1,"retry advance");
        return $"15-E passed {checks} checks";
    }
}
