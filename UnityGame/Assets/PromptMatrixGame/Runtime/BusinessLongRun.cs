#if DEVELOPMENT_BUILD || UNITY_EDITOR || DEBUG
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class BusinessSave
    {
        // Fixture setup only. Capture the real command journal in memory between posted days.
        private sealed class FixtureJournal : ICustomerJournal
        {
            public string Fingerprint { get; }
            public string Notice => null;
            public bool Uncertain => false;
            public byte[] Bytes { get; private set; }
            public ServicePolicy Policy { get; }
            public bool UsesTraining { get; }
            public ICustomerSeating Seating { get; set; }
            public FixtureJournal(string fingerprint, ServicePolicy policy=ServicePolicy.Standard, bool training=false)
            {
                Fingerprint = fingerprint;
                Policy = policy;
                UsesTraining = training;
            }
            public byte[] Load() => null;
            public void Write(byte[] payload) => Bytes = payload;
        }

        private void AppendFixtureDay()
        {
            Require(Phase == BusinessPhase.Preparing && RuleVersion == PlannedRule);
            bool buy = book.NextDay == 2;
            var f = NewFloor(4,buy);
            var capture = new FixtureJournal(file.Fingerprint);
            f.Attach(capture);
            book.Open(f,buy);
            Require(f.ChangeMode(f.Revision,ServiceMode.Automatic));
            for(int step=0; !f.Finished && step<60; step++) Require(f.Advance(f.Revision));
            Require(f.Finished);
            book.Close(f);
            journals.Add(capture.Bytes);
            if(buy) PurchaseDay=2;
            Generation+=2+f.Generation;
            Save(BusinessPhase.Preparing);
        }

        internal static void VerifyYears(string root, Func<string,string> resolve, bool daily,
            Action<BusinessSave,int> switchWindow=null)
        {
            var id=Guid.NewGuid();
            var guests=new[]{"match","other","third","fourth"};
            var types=new[]{"A","B","C","D"};
            bool Match(string s,string g)=>g=="match" || s=="staff2";
            ManualFloor Factory(uint seed,int seats,int capacity)=>new ManualFloor(
                new[]{"staff","staff2","staff3","staff4"},guests,
                (s,g,i,n)=>new NormalPlaySessionV3(types,i,Match(s,g),n,
                    (t,a,r)=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
                    (a,b,c,d)=>new NormalPlayAsset($"{a}-{b}-{c}-{d%3+1}","mock.png","台詞","描写")),
                seed,seats,capacity:capacity,interactions:types,affinity:Match);
            BusinessSave Load(bool create=false)=>new BusinessSave(root,resolve,new string('e',64),id,Factory,
                create,guests,create?(uint?)42:null);
            var b=Load(true);
            using var log=new StreamWriter(resolve(Path.Combine(root,"year.csv"))){AutoFlush=true};
            using var timings=new StreamWriter(resolve(Path.Combine(root,"timings.csv"))){AutoFlush=true};
            log.WriteLine("Day,Kind,Guests,Times,Opening,Completed,Full,Timeout,Closing,Sales,Net,Balance,Regular,Requests,Met");
            timings.WriteLine("Day,Operation,Bytes,MedianMs,MaxMs");
            for(int day=1;day<=365;day++)
            {
                if(b.History.Count<day) b.AppendFixtureDay();
                if(daily) b=Load();
                var d=b.History.Last();
                var p=b.plans[day-1];
                var requests=d.Visits.Where(v=>v.Status==VisitStatus.Completed && v.PreferredEmployee!=null).ToArray();
                using var stream=new MemoryStream();
                using(var writer=new BinaryWriter(stream)) b.mornings[day-1].Write(writer);
                Require(d.Day==day && p.Guests.SequenceEqual(d.Visits.Select(v=>v.Guest)));
                log.WriteLine($"{day},{p.Kind},{string.Join("/",p.Guests)},{string.Join("/",p.Times)},{Convert.ToBase64String(stream.ToArray())},"+
                    $"{d.Count(VisitStatus.Completed)},{d.Count(VisitStatus.Full)},{d.Count(VisitStatus.Timeout)},{d.Count(VisitStatus.Closing)},"+
                    $"{d.Sales},{d.Net},{d.Closing},{p.PreferredEmployees.Count(x=>x!=null)},{requests.Length},{requests.Count(v=>v.Employee==v.PreferredEmployee)}");
                if(daily || (day!=30 && day!=100 && day!=365)) continue;
                long size=new FileInfo(b.PathName).Length;
                void Measure(string operation,int count,Action<int> action)
                {
                    var ms=new double[count];
                    for(int i=0;i<count;i++)
                    {
                        var watch=Stopwatch.StartNew();
                        action(i);
                        ms[i]=watch.Elapsed.TotalMilliseconds;
                    }
                    Array.Sort(ms);
                    double median=(ms[(count-1)/2]+ms[count/2])/2;
                    timings.WriteLine(FormattableString.Invariant($"{day},{operation},{size},{median:F3},{ms.Last():F3}"));
                }
                Measure("Reload",5,i=>{var copy=Load();Require(copy.Balance==b.Balance && copy.History.Count==day);});
                Measure("Analysis",20,i=>Require(new BusinessAnalysis(b,i%2==0?7:30).Current.LastDay==day));
                if(switchWindow!=null)
                    Measure("SwitchUI",20,i=>switchWindow(b,i%2==0?7:30));
                // Time 20 actual journal commits on the next day.
                Measure("Open",1,i=>b.Open(b.Generation,4));
                Require(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic));
                Measure("AdvanceSave",20,i=>Require(b.Floor.Advance(b.Floor.Revision)));
                while(!b.Floor.Finished) Require(b.Floor.Advance(b.Floor.Revision));
                b.Close(b.Generation);
                b.PrepareNext(b.Generation);
                if(day==365)
                {
                    var bytes=File.ReadAllBytes(b.PathName);
                    var copy=(byte[])bytes.Clone();
                    Measure("IteratorCompare",20,i=>Require(bytes.SequenceEqual(copy)));
                    Measure("SpanCompare",20,i=>Require(bytes.AsSpan().SequenceEqual(copy)));
                }
            }
        }
    }
#if STAGE11H_DAILY
    public static class DailyReloadChecks
    {
        public static void Run(string root) => BusinessSave.VerifyYears(root,PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,true);
    }
#endif
}
#endif
