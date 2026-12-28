using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static partial class TrainingSaveChecks
{
    public static string VerifyAnalysis19(string directory)
    {
        root=directory;
        customers=()=>Profiles();
        var old=Load(Guid.NewGuid(),11);
        Prepare(old,1);
        while(!old.Floor.Finished) Check(old.Floor.Advance(old.Floor.Revision),"legacy step");
        old.Close(old.Generation);
        Check(new BusinessAnalysis(old,7).Current.Personalities==null,"legacy unavailable");

        var neutral=Career(Guid.NewGuid(),new PersonalityRoster(Staff.Select(id=>
            (id,"standard","standard","none"))),true);
        Prepare(neutral,1);
        while(!neutral.Floor.Finished) Check(neutral.Floor.Advance(neutral.Floor.Revision),"neutral step");
        neutral.Close(neutral.Generation);
        var plain=new BusinessAnalysis(neutral,7).Current.Personalities.Employees.Values;
        Check(plain.Sum(r=>r.Total.Actions)>0 && plain.All(r=>r.Eligible==0 && r.Activated==0 &&
            r.Applied==0 && r.ActivationRate==null && r.ApplicationRate==null),"no skill");

        var b=Career(Guid.NewGuid(),Mixed(),true);
        var eligible=new List<(int Day,string Employee)>();
        var empty=new BusinessAnalysis(b,7).Current;
        var raw=new List<(int Day,string Employee,int Stars,PlayEntryV3 Entry)>();
        PeriodSummary first=null;
        for(int day=1;day<=60;day++)
        {
            Prepare(b,day);
            var f=b.Floor;
            while(!f.Finished) Check(f.Advance(f.Revision),"step");
            foreach(var v in f.Visits.Where(v=>v.Status==VisitStatus.Completed))
            {
                var profile=v.Session.Personality;
                if(profile.Skill=="start" || profile.Skill=="focus" ||
                    (profile.Skill=="backup" && v.Advice?.PreferredEmployee!=null && v.Advice.PreferredEmployee!=v.Employee) ||
                    (profile.Skill=="welcome" && profile.Welcome) || (profile.Skill=="comfort" && profile.Regular))
                    eligible.Add((day,v.Employee));
                foreach(var t in v.History.Where(t=>t.Action!=null))
                    raw.Add((day,v.Employee,f.CustomerSeating.Affinity(v.Employee,v.Guest).Stars,t));
            }
            b.Close(b.Generation);
            if(day==1) first=new BusinessAnalysis(b,7).Current;
            if(day<60) b.PrepareNext(b.Generation);
        }
        Check(empty.Personalities.Employees.Count==0 && empty.Personalities.TopRequestShare==null,"empty");
        Check(first.Personalities.Employees.Count==4 && first.Personalities.TopRequestShare==null,"before hire");
        var before=File.ReadAllBytes(b.PathName);
        var copy=Career(b.Id,Mixed());
        int periods=0;
        void Verify(PeriodSummary period)
        {
            periods++;
            var days=period.Days.Select(d=>d.Day).ToHashSet();
            var actions=raw.Where(a=>days.Contains(a.Day)).ToArray();
            var visits=period.Days.SelectMany(d=>d.Visits).Where(v=>v.Status==VisitStatus.Completed).ToArray();
            var summary=period.Personalities;
            var rows=summary.Employees.Values;
            Check(summary.Employees.Count==5 && rows.Sum(r=>r.Completed)==period.Completed,"completed");
            Check(rows.Sum(r=>r.Requests)==period.Requests && rows.Sum(r=>r.Met)==period.Met &&
                rows.Sum(r=>r.Backup)==period.Requests-period.Met,"requests");
            double? Top(IEnumerable<string> ids) => ids.GroupBy(x=>x).Select(g=>(double?)g.Count()/ids.Count()).Max();
            Check(summary.TopRequestShare==Top(visits.Select(v=>v.PreferredEmployee).Where(x=>x!=null)) &&
                summary.TopCompletionShare==Top(visits.Select(v=>v.Employee)),"shares");
            foreach(var id in Staff)
            {
                var row=summary.Employees[id];
                var served=visits.Where(v=>v.Employee==id).ToArray();
                var entries=actions.Where(a=>a.Employee==id).ToArray();
                Check(row.Personality=="bright" && row.Skill==Skills[Array.IndexOf(Staff,id)],"profile");
                Check(row.WorkDays==period.Days.Count(d=>d.Schedule.Shifts.TryGetValue(id,out var s) &&
                    s.Kind!=ShiftKind.Off),"work days");
                Check(row.Completed==served.Length && row.Total.AverageSatisfaction==served.Average(v=>v.Satisfaction) &&
                    row.Total.Actions==entries.Length,"quality");
                Check(row.Eligible==eligible.Count(a=>days.Contains(a.Day) && a.Employee==id),"eligible");
                Check(row.Activated==entries.Count(a=>a.Entry.Personality?.ActivatedSkill!=null) &&
                    row.Applied==entries.Count(a=>a.Entry.Personality?.SkillApplied==true) &&
                    row.Applied<=row.Activated && row.Activated<=row.Eligible && row.Eligible<=row.Completed,"skills");
                Check(row.Backup==served.Count(v=>v.PreferredEmployee!=null && v.PreferredEmployee!=id) &&
                    row.Requests==visits.Count(v=>v.PreferredEmployee==id),"assignment");
                for(int star=0;star<4;star++)
                {
                    var dist=row.ByStars[star];
                    var subset=entries.Where(a=>a.Stars==star).ToArray();
                    Check(dist.Actions==subset.Length,"actions");
                    foreach(var reaction in NormalPlayRulesV2.Reactions)
                    {
                        int n=subset.Count(a=>a.Entry.Action.ReactionId==reaction);
                        Check(dist.Counts[reaction]==n && dist.Rate(reaction)==
                            (subset.Length==0?(double?)null:(double)n/subset.Length),"distribution");
                    }
                }
            }
        }
        foreach(var game in new[]{b,copy})
            foreach(int window in new[]{7,30})
                foreach(var kind in Enum.GetValues(typeof(ArrivalKind)).Cast<ArrivalKind?>().Prepend(null))
                {
                    var analysis=new BusinessAnalysis(game,window,kind);
                    Verify(analysis.Current);
                    Verify(analysis.Previous);
                }
        Check(before.SequenceEqual(File.ReadAllBytes(b.PathName)),"read only");
        var recent=new BusinessAnalysis(copy,30).Current.Personalities;
        File.WriteAllLines(Path.Combine(root,"recent.tsv"),new[]{"Employee  Completed  Eligible  Activated  Applied  Requests  Met  Backup"}
            .Concat(recent.Employees.Select(p=>$"{p.Key}  {p.Value.Completed}  {p.Value.Eligible}  {p.Value.Activated}  {p.Value.Applied}  {p.Value.Requests}  {p.Value.Met}  {p.Value.Backup}"))
            .Select(s=>s.Replace("  ","\t")));
        return $"PASS {periods} periods, {raw.Count} actions, {checks} checks";
    }
}
