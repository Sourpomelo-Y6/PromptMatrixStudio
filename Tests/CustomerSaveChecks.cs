using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static partial class TrainingSaveChecks
{
    static ICustomerDay Profiles(bool reorder=false,bool change=false)
    {
        var staff=Staff.ToDictionary(id=>id,id=>new[]{id,"kind"});
        if(change) staff["e"]=new[]{"e","other"};
        var guests=Guests.ToDictionary(g=>g,g=>new[]{Staff[Array.IndexOf(Guests,g)],"kind"});
        if(reorder) Array.Reverse(guests["one"]);
        return new CustomerDay(staff,guests);
    }

    static string CustomerState(BusinessSave b)
    {
        if(!b.UsesCustomers) return "";
        var m=((CustomerDay)b.Customers).Morning;
        string Record(string g,string s)
        {
            var p=m.Record(g,s);
            return $"{p.Days}/{p.Recent}/{p.Last}/{p.Score}";
        }
        return $"{m.Day}:"+string.Join(",",Staff.Select(s=>m.Completed(s)))+"|"+
            string.Join(";",Guests.Select(g=>$"{m.Preferred(g)}/{m.RegularSince(g)}/{m.SatisfiedDays(g)}/"+
                string.Join(",",Staff.Select(s=>Record(g,s)))))+"|"+
            string.Join(";",b.History.SelectMany(d=>d.Visits).Select(v=>
                $"{v.Guest}/{v.Employee}/{v.PreferredEmployee}/{v.Reason}/{v.Fallback}/{v.Satisfaction}"))+"|";
    }

    public static string RunCustomers(string directory)
    {
        root=directory;
        format=9;
        length=36;
        customers=()=>Profiles();
        customerState=CustomerState;
        var b=Load(Guid.NewGuid(),9);
        var bytes=File.ReadAllBytes(b.PathName);
        customers=null;
        Reject<InvalidDataException>(()=>Load(b.Id));
        customers=()=>Profiles(reorder:true);
        Reject<InvalidDataException>(()=>Load(b.Id));
        customers=()=>Profiles(change:true);
        Reject<InvalidDataException>(()=>Load(b.Id));
        Check(bytes.SequenceEqual(File.ReadAllBytes(b.PathName)),"definition mismatch changed save");
        customers=()=>throw new Exception("legacy loaded profiles");
        var legacy=Load(Guid.NewGuid(),8);
        legacy.Open(legacy.Generation,4,schedule:legacy.Suggest(StaffingPolicy.Forecast,4).Schedule);
        var restored=Load(legacy.Id);
        Check(restored.RuleVersion==8 && restored.Customers==null && restored.UsesTraining,"format 8");
        customers=()=>Profiles();
        Damage();
        Intervention();
        ReplayDamage();
        var continuous=Play(false);
        var resumed=Play(true);
        Check(State(continuous)==State(resumed),"customer history");
        var m=((CustomerDay)resumed.Customers).Morning;
        Check(m.Day==length+1 && Guests.All(g=>m.Preferred(g)!=null),"regulars");
        Check(Guests.Any(g=>Staff.Any(s=>m.Record(g,s).Recent<m.Record(g,s).Days)),"window expired");
        int changes=Guests.Sum(g=>{
            var sequence=resumed.History.SelectMany(d=>d.Visits)
                .Where(v=>v.Guest==g && v.PreferredEmployee!=null).Select(v=>v.PreferredEmployee).ToArray();
            return sequence.Zip(sequence.Skip(1),(x,y)=>x!=y).Count(x=>x);
        });
        Check(changes>0,"preference change");
        Check(resumed.History.Skip(5).Take(12).SelectMany(d=>d.Visits)
            .Any(v=>v.Fallback==PreferenceFallback.DayOff),"absent preferred employee");
        return $"PASS {checks} checks, {restores} restores, {length} days, {changes} observed preference changes, balance={resumed.Balance}";
    }
}
