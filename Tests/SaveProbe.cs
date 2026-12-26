using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Globalization;

namespace PromptMatrixGame.Rules
{
    public static class Probe
    {
        static readonly long[] ticks = new long[6];
        static long last;
        public static Guid Id;
        private static byte[] expected;
        public static bool Matched { get; private set; }
        public static void Prepare(string id,string path)
        {
            Id=Guid.ParseExact(id,"N");
            expected=File.ReadAllBytes(PromptMatrixStudio.Common.StudioStorage.ResolveDataFile(path));
        }
        internal static bool Check(byte[] payload)
        {
            if(expected==null) return false;
            using var sha=System.Security.Cryptography.SHA256.Create();
            if(!expected.AsSpan().SequenceEqual(payload.Concat(sha.ComputeHash(payload)).ToArray()))
                throw new InvalidDataException("Re-encoded slot mismatch");
            return Matched=true;
        }
        static StreamWriter log;
        internal static void Reset()
        {
            Array.Clear(ticks,0,ticks.Length);
            last=Stopwatch.GetTimestamp();
        }
        internal static void Mark(int index)
        {
            long now=Stopwatch.GetTimestamp();
            ticks[index]+=now-last;
            last=now;
        }
        internal static void Record(int day,string op) =>
            log.WriteLine($"{day},{op},"+string.Join(",",ticks.Select(t=>
                (1000.0*t/Stopwatch.Frequency).ToString("F4",CultureInfo.InvariantCulture))));

        public static void Run(string root,bool baseline)
        {
            using var writer=new StreamWriter(Path.Combine(root,"parts.csv")){AutoFlush=true};
            log=writer;
            log.WriteLine("day,op,load,serialize,write,morning,replay,other");
            File.WriteAllText(Path.Combine(root,"variant.txt"),baseline?"8e8b4da":"current");
            StaffingYearChecks.Run(root,true);
        }
    }
}
