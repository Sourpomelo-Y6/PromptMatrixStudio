#if DEVELOPMENT_BUILD || UNITY_EDITOR || DEBUG
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class BusinessSave
    {
        // Independent of business and visit GUIDs. Include tomorrow's conditions and all posted outcomes.
        private string StaffingRecord()
        {
            var d=History.Last();
            var p=plans[d.Day-1];
            using var stream=new MemoryStream();
            using(var w=new BinaryWriter(stream))
            {
                WritePlan(w,p);
                if(UsesPolicies) { w.Write((byte)d.Policy); w.Write((byte)Policy); }
                WriteStaff(w,d.Schedule,d.Deferred,d.HiredOn,d.Day,d.Costs);
                WriteFatigue(w,d);
                if(UsesTraining)
                {
                    WriteGrowth(w,d);
                    foreach(var id in eligible.Where(d.HiredOn.ContainsKey))
                    {
                        w.Write((byte)d.NextTraining[id].Policy);
                        w.Write((byte)PlannedTraining(id));
                        w.Write((byte)TrainingOf(id).Talent);
                    }
                }
                if(UsesEquipment) w.Write((byte)d.Costs.Purchased);
                foreach(var v in d.Visits)
                {
                    w.Write((byte)v.Status);
                    w.Write(v.Employee??"");
                    w.Write(v.RecommendedEmployee??"");
                    w.Write(v.PreferredEmployee??"");
                    w.Write((byte)v.Reason);
                    w.Write((byte)v.Fallback);
                    w.Write((byte)v.WaitReasons);
                    w.Write(v.Paid??-1);
                    w.Write(v.RawSatisfaction??-1);
                    w.Write(v.Satisfaction??-1);
                    w.Write(v.ExtensionSteps);
                    w.Write(v.Actions.Count);
                    foreach(var a in v.Actions) { w.Write(a.Id); w.Write(a.Count); }
                }
                Opening.Write(w);
                WritePlan(w,CurrentPlan);
            }
            int Count(VisitStatus state)=>d.Count(state);
            return $"{d.Day},{p.Kind},{d.Visits.Count},{Count(VisitStatus.Completed)},{Count(VisitStatus.Timeout)},"+
                $"{Count(VisitStatus.Full)},{Count(VisitStatus.Closing)},{d.Sales},{d.Costs.Wages},{d.Costs.Retainers},"+
                $"{d.Costs.Hiring},{d.Costs.Purchase},{d.Costs.Maintenance},{d.Net},{d.Closing},"+
                $"{d.Schedule.Shifts.Values.Count(s=>s.Kind==ShiftKind.Off)},{d.NextFatigue.Values.Count(x=>x==100)},"+
                $"{d.Visits.Sum(v=>v.ExtensionSteps)},{Convert.ToBase64String(stream.ToArray())}";
        }

        internal static void VerifyStaffingYear(string root,Func<string,string> resolve,bool restart,
            Action<BusinessSave,int> render=null,bool equipment=false,bool policies=false,bool training=false,bool endurance=false,bool customers=false,bool marketing=false,
            Action<BusinessSave,int> editGoals=null, Func<BusinessSave,string> goalSnapshot=null,
            Action<BusinessAnalysis> inspectGoals=null, PersonalityRoster roster=null)
        {
            bool goals=editGoals!=null;
            Require(!goals || (marketing && goalSnapshot!=null && inspectGoals!=null));
            var id=Guid.NewGuid();
            var staff=new[]{"staff","staff2","staff3","staff4","staff5"};
            var guests=new[]{"match","other","third","fourth"};
            var types=new[]{"A","B","C","D"};
            bool Match(string s,string g)=>g=="match" || s=="staff2";
            ManualFloor Factory(uint seed,int seats,int cap)=>new ManualFloor(staff,guests,
                (s,g,i,n)=>new NormalPlaySessionV3(types,i,Match(s,g),n,
                    (t,a,r)=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
                    (a,b,c,d)=>new NormalPlayAsset($"{a}-{b}-{c}-{d%3+1}","mock.png","台詞","描写")),
                seed,seats,capacity:cap,interactions:types,affinity:Match);
            BusinessSave Load(bool create=false)=>new BusinessSave(root,resolve,new string('a',64),id,Factory,
                create,guests,create?(uint?)42:null,create?staff.Take(4):null,create && equipment,create && policies,create && training,
                customerFactory:customers ? (Func<ICustomerDay>)Profiles : null,newCampaigns:create && marketing,newGoals:create && goals,
                newPersonality:create && roster!=null,personalityRoster:roster);
            ICustomerDay Profiles()=>new CustomerDay(
                staff.ToDictionary(s=>s,s=>new[]{s,"kind"}),
                guests.ToDictionary(g=>g,g=>new[]{staff[Array.IndexOf(guests,g)],"kind"}));
            var b=Load(true);
            Require(b.UsesCustomers==customers);
            using var pairs=customers ? new StreamWriter(resolve(Path.Combine(root,"pairs.csv"))) : null;
            pairs?.WriteLine("Day,Guest,Employee,Preferred,Next,Done,Sales,Satisfied,Days,Recent,Last");
            int days=policies && !restart ? 1000 : 365;
            using var log=new StreamWriter(resolve(Path.Combine(root,"year.csv"))){AutoFlush=true};
            using var times=new StreamWriter(resolve(Path.Combine(root,"timings.csv"))){AutoFlush=true};
            log.WriteLine("Day,Kind,Visits,Done,Timeout,Full,Closing,Sales,Wages,Retainers,Hiring,Purchase,Maintenance,Net,Balance,Off,Caps,Extension,Detail"+(policies?",Policy,Generation":""));
            times.WriteLine("Day,Operation,Bytes,MedianMs,MaxMs");
            using var growth=endurance ? new StreamWriter(resolve(Path.Combine(root,"training.csv"))){AutoFlush=true} : null;
            growth?.WriteLine("Day,Employee,Talent,Policy,Service,ServiceXP,Speed,SpeedXP,Stamina,StaminaXP,Credit,Fatigue,Shift,Assigned,Completed");
            using var ads=marketing ? new StreamWriter(resolve(Path.Combine(root,"campaign.csv"))){AutoFlush=true} : null;
            ads?.WriteLine("Day,Ad,Spread,Season,Event,Fallback,Trimmed,AdCost,EventCost,Natural,Advertising,Events,Routes");
            using var personalityLog=roster==null?null:new StreamWriter(resolve(Path.Combine(root,"personality.csv")));
            personalityLog?.WriteLine("Day,Employee,Skill,Work,Done,Eligible,Activated,Applied,Requests,Met,Backup,Score,Normal,Favorable,Eager,Confused,Refuse,Down");
            string PersonalityRow(BusinessSave game)
            {
                var d=game.History.Last();
                var done=d.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
                return string.Join("\n",staff.Where(d.HiredOn.ContainsKey).Select(key=>
                {
                    var served=done.Where(v=>v.Employee==key).ToArray();
                    return string.Join(",",new object[]{d.Day,key,roster.For(key).Skill,d.Schedule.Shifts[key].Kind==ShiftKind.Off?0:1,
                        served.Length,served.Count(v=>v.Personality.Eligible),served.Count(v=>v.Personality.Activated),
                        served.Count(v=>v.Personality.Applied),done.Count(v=>v.PreferredEmployee==key),
                        served.Count(v=>v.PreferredEmployee==key),served.Count(v=>v.PreferredEmployee!=null && v.PreferredEmployee!=key),
                        served.Sum(v=>v.Satisfaction.Value),string.Join(",",Enumerable.Range(0,6).Select(i=>served.Sum(v=>v.Personality.Reactions[i])))});
                }));
            }
            using var goalLog=goals ? new StreamWriter(resolve(Path.Combine(root,"goals.csv"))){AutoFlush=true} : null;
            goalLog?.WriteLine("Day,Seats,Score,Wait,Regular,Requests,Met,Staff,Grown,Favorite,Quality,Comfort,Support,Popularity,Title,Badges,Short,Medium,Results,Finished,Best,NewAwards");
            int commits=0;
            for(int day=1;day<=days;day++)
            {
                bool benchmark=day==30 || day==100 || day==365 || day==1000;
                bool disk=restart || benchmark || (policies && (!training || endurance) && day<=365);
                var choice=(ServicePolicy)((day-1)%3);
                var buy=day==2 ? Equipment.WaitingArea :
                    equipment && day==10 ? Equipment.Comfort :
                    equipment && day==15 ? Equipment.FifthSeat :
                    equipment && day==20 ? Equipment.RestRoom : Equipment.None;
                var suggestion=b.Suggest(StaffingPolicy.Forecast,4,buy,day==3?new[]{staff[4]}:null);
                Require(suggestion.Shortfall==0 && b.CurrentPlan.Day==day);
                if(marketing)
                {
                    var cal=new CampaignCalendar(day);
                    var ad=day<5 ? CampaignAd.None : new[]{CampaignAd.None,CampaignAd.Flyer,CampaignAd.Regulars,
                        CampaignAd.Large,CampaignAd.None,CampaignAd.Flyer,CampaignAd.Social}[day%7];
                    bool spread=day%7==5;
                    var preview=b.PreviewCampaign(4,suggestion.Schedule,buy,ad,cal.Active,spread);
                    if(preview.Issue!=CampaignIssue.None) ad=CampaignAd.None;
                    b.SaveCampaign(b.Generation,4,suggestion.Schedule,buy,ad,cal.Active,spread);
                    commits++;
                    suggestion=b.Suggest(StaffingPolicy.Forecast,4,buy,day==3?new[]{staff[4]}:null);
                    Require(suggestion.Shortfall==0);
                }
                if(goals)
                {
                    var before=b.Generation;
                    editGoals(b,day);
                    commits+=checked((int)(b.Generation-before));
                }
                var forecast=b.Tomorrow;
                string trainee=staff[(day-1)%suggestion.Schedule.Shifts.Count];
                var focus=(TrainingPolicy)(((day-1)/30+Array.IndexOf(staff,trainee))%4);
                ManualFloor f;
                FixtureJournal capture=null;
                if(disk)
                {
                    b.SaveDraft(b.Generation,4,suggestion.Schedule,buy,policy:policies?(ServicePolicy?)choice:null,
                        trainingId:endurance?trainee:null,trainingPolicy:endurance?(TrainingPolicy?)focus:null);
                    b.OpenDraft(b.Generation);
                    f=b.Floor;
                }
                else
                {
                    // The same command log is committed in the morning snapshot, like Stage 11-H.
                    if(policies) b.Policy=choice;
                    f=b.NewFloor(4,buy,suggestion.Schedule,false);
                    capture=new FixtureJournal(b.file.Fingerprint,b.Policy,training);
                    b.book.Open(f,buy,policies:endurance ?
                        new Dictionary<string,TrainingPolicy>{{trainee,focus}} : null);
                    capture.Seating=b.Customers;
                    f.Attach(capture);
                }
                Require(f.ChangeMode(f.Revision,ServiceMode.Automatic));
                var steps=new List<double>();
                for(int step=0;step<60 && !f.Finished;step++)
                {
                    var timer=Stopwatch.StartNew();
                    Require(f.Advance(f.Revision));
                    steps.Add(timer.Elapsed.TotalMilliseconds);
                }
                Require(f.Finished);
                if(disk)
                {
                    b.Close(b.Generation);
                    b.PrepareNext(b.Generation);
                    commits+=4+f.Generation;
                }
                else
                {
                    b.book.Close(f);
                    b.journals.Add(capture.Bytes);
                    if(buy==Equipment.WaitingArea) b.PurchaseDay=day;
                    b.Generation+=2+f.Generation;
                    b.Save(BusinessPhase.Preparing);
                }
                if(equipment) Require(b.UsesEquipment && b.History.Last().Costs.Purchased==buy &&
                    f.SeatCount==(day>=15?5:4) && f.WaitingPatience==(day>=10?5:4));
                if(policies) Require(b.UsesPolicies && f.Policy==choice && b.History.Last().Policy==choice &&
                    ((training && !endurance) || day>365 || b.Generation==commits+1));
                if(endurance)
                {
                    var d=b.History.Last();
                    Require(b.RuleVersion==(roster!=null?12:goals?11:marketing?10:customers?9:8) && d.NextTraining[trainee].Policy==focus);
                    foreach(var key in staff.Where(d.HiredOn.ContainsKey))
                    {
                        var g=d.NextTraining[key];
                        var visits=d.Visits.Where(v=>v.Employee==key).ToArray();
                        Require(g.LastSettledDay==day && g.Policy==b.PlannedTraining(key));
                        growth.WriteLine($"{day},{key},{g.Talent},{g.Policy},{g.Service.Level},{g.Service.Points},{g.Speed.Level},{g.Speed.Points},{g.Stamina.Level},{g.Stamina.Points},{g.SpeedCredit},{d.NextFatigue[key]},{d.Schedule.Shifts[key].Kind},{visits.Length},{visits.Count(v=>v.Status==VisitStatus.Completed)}");
                    }
                }
                if(customers)
                {
                    var morning=((CustomerDay)b.Customers).Morning;
                    Require(morning.Day==day+1);
                    foreach(var guest in guests)
                    foreach(var employee in staff)
                    {
                        var record=morning.Record(guest,employee);
                        var done=b.History.Last().Visits.Where(v=>v.Guest==guest && v.Employee==employee &&
                            v.Status==VisitStatus.Completed).ToArray();
                        pairs.WriteLine($"{day},{guest},{employee},{b.PreferredOn(day,guest)},{morning.Preferred(guest)},{done.Length},{done.Sum(v=>v.Paid)},{done.Count(v=>v.Satisfaction>=ServiceRecords.SatisfactionThreshold)},{record.Days},{record.Recent},{record.Last}");
                    }
                }
                string CampaignRow(BusinessSave sample)
                {
                    var plan=sample.CampaignOn(day);
                    var d=sample.History.Last();
                    var cost=d.Costs.Campaign;
                    Require(sample.CurrentCampaign==null && plan.Total==cost.Total &&
                        d.Visits.Select(v=>v.Source).SequenceEqual(plan.Arrivals.Select(a=>a.Source)));
                    var routes=string.Join(";",d.Visits.Select(v=>$"{v.Source}:{v.Status}:{v.Paid??0}"));
                    return $"{day},{cost.Ad},{cost.Spread},{new CampaignCalendar(day).Season},{plan.EventRequested},{plan.EventFallback},{plan.Trimmed},{cost.AdCost},{cost.EventCost},{plan.Natural.Times.Count},{plan.AdCount},{plan.EventCount},{routes}";
                }
                var campaignRow=marketing?CampaignRow(b):null;
                ads?.WriteLine(campaignRow);
                var row=b.StaffingRecord();
                var goalRow=goalSnapshot?.Invoke(b);
                goalLog?.WriteLine(goalRow);
                var personalityRow=roster==null?null:PersonalityRow(b);
                personalityLog?.WriteLine(personalityRow);
                Require(b.CurrentPlan.Kind==forecast && b.Balance==2500+b.book.TotalNet);
                void Record(string name,List<double> samples)
                {
                    samples.Sort();
                    double mid=(samples[(samples.Count-1)/2]+samples[samples.Count/2])/2;
                    times.WriteLine(FormattableString.Invariant($"{day},{name},{new FileInfo(b.PathName).Length},{mid:F3},{samples.Last():F3}"));
                }
                if(restart || benchmark)
                {
                    var reload=new List<double>();
                    for(int j=0;j<(benchmark?3:1);j++)
                    {
                        var timer=Stopwatch.StartNew();
                        var copy=Load();
                        reload.Add(timer.Elapsed.TotalMilliseconds);
                        Require(copy.Generation==b.Generation && copy.StaffingRecord()==row &&
                            copy.History.Last().Visits.Select(v=>v.Id).SequenceEqual(b.History.Last().Visits.Select(v=>v.Id)));
                        if(customers)
                        {
                            var before=((CustomerDay)b.Customers).Morning;
                            var after=((CustomerDay)copy.Customers).Morning;
                            Require(after.Day==before.Day);
                            foreach(var guest in guests)
                            {
                                Require(before.Preferred(guest)==after.Preferred(guest));
                                foreach(var employee in staff)
                                    Require(before.Record(guest,employee).Equals(after.Record(guest,employee)) &&
                                        before.Completed(employee)==after.Completed(employee));
                            }
                        }
                        if(marketing) Require(CampaignRow(copy)==campaignRow);
                        if(goals) Require(goalSnapshot(copy)==goalRow);
                        if(roster!=null) Require(PersonalityRow(copy)==personalityRow);
                        if(restart) b=copy;
                    }
                    Record("Reload",reload);
                    Record("AdvanceSave",steps);
                }
                if(benchmark)
                {
                    var analysis=new List<double>();
                    var ui=new List<double>();
                    var goalTimes=new List<double>();
                    for(int j=0;j<20;j++)
                    {
                        int window=j%2==0?7:30;
                        var timer=Stopwatch.StartNew();
                        var report=new BusinessAnalysis(b,window);
                        var period=report.Current;
                        if(endurance) Require(period.Training.Total.Completed==period.Completed &&
                            period.Training.Policies.Values.Sum(s=>s.Experience)==period.Training.Total.Experience);
                        if(customers) Require(period.Customers.Stars.Values.Sum(x=>x.Total.Completed)==period.Completed);
                        if(marketing) Require(period.Campaigns.Total.Added.Cost==period.Days.Sum(d=>d.Costs.Campaign.Total) &&
                            period.Campaigns.Total.Net==period.Net);
                        analysis.Add(timer.Elapsed.TotalMilliseconds);
                        Require(period.Net==period.Days.Sum(d=>d.Net) && period.Employees.Values.Sum(e=>e.Wages)==period.Wages);
                        if(goals)
                        {
                            timer.Restart();
                            inspectGoals(report);
                            goalTimes.Add(timer.Elapsed.TotalMilliseconds);
                        }
                        if(render==null) continue;
                        timer.Restart();
                        render(b,window);
                        ui.Add(timer.Elapsed.TotalMilliseconds);
                    }
                    Record("Analysis",analysis);
                    if(goals) Record("GoalDetails",goalTimes);
                    if(render!=null) Record("SwitchUI",ui);
                }
                log.WriteLine(row+(policies?$",{choice},{b.Generation}":""));
                if(!marketing && day==365) Require(b.History.Sum(d=>d.Visits.Count)==2737);
            }
            Require(b.PurchaseDay==2 && b.HiredOn["staff5"]==3 && b.History.Sum(d=>d.Costs.Hiring)==3000 &&
                b.CurrentPlan.Day==days+1);
            File.WriteAllText(resolve(Path.Combine(root,"result.txt")),
                $"PASS days={days} visits={b.History.Sum(d=>d.Visits.Count)} balance={b.Balance} diskOperations={commits} generation={b.Generation}");
        }
    }
#if STAGE12I_DAILY
    public static class StaffingYearChecks
    {
        public static void Campaigns(string root)=>BusinessSave.VerifyStaffingYear(root,
            PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,true,null,true,true,true,true,true,true);
        public static void Customers(string root,bool daily)=>BusinessSave.VerifyStaffingYear(root,
            PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,daily,null,true,true,true,daily,true);
        public static void Endurance(string root)=>BusinessSave.VerifyStaffingYear(root,
            PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,true,null,true,true,true,true);
        public static void Training(string root)=>BusinessSave.VerifyStaffingYear(root,
            PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,false,null,true,true,true);
        public static void Run(string root,bool equipment=false,bool policies=false)=>BusinessSave.VerifyStaffingYear(root,
            PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,true,null,equipment,policies);
    }
#endif
}
#endif
