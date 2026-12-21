using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class ProgressionSaveChecks
{
    private static int checks;
    private static string root;
    private static readonly string fp = new string('d', 64);
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    internal static ManualFloor Factory(uint seed, int seats, int capacity) =>
        new ManualFloor(new[] { "staff" }, new[] { "guest" },
            (s, g, i, n) => new NormalPlaySessionV3(new[] { "A" }, i, true, n,
                (a, b, c) => true, (a, b, c, d) => new NormalPlayAsset("mock", "mock.png", "台詞", "描写")),
            seed, seats, capacity: capacity, schedule: new[] { 0, 11 }, interactions: new[] { "A" });

    private static BusinessSave Load(Guid id, bool create = false) =>
        new BusinessSave(root, StudioStorage.ResolveDataFile, fp, id, Factory, create);

    private static FloorStorage Store(Guid id) =>
        new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root, "Businesses")), fp, id);

    private static void Corrupt(Guid id)
    {
        var store = Store(id);
        var data = store.Load();
        using var r = new BinaryReader(new MemoryStream(data));
        Check(r.ReadInt32() == 3 && r.ReadString() == fp, "format");
        r.ReadBytes(16 + 8 + 1 + 8 + 4 + 4);
        int rule = (int)r.BaseStream.Position;
        r.ReadBytes(8 + 8);
        int morning = (int)r.BaseStream.Position;
        r.ReadBytes(12);
        int length = r.ReadInt32();
        r.ReadBytes(length + 32 + 4 + 16);
        r.ReadString();
        r.ReadByte();
        r.ReadString();
        r.ReadInt32();
        int score = (int)r.BaseStream.Position;
        foreach (int index in new[] { 0, rule, rule + 4, morning, score, data.Length - 1 })
        {
            var copy = (byte[])data.Clone();
            copy[index] ^= 4;
            store.Write(copy);
            try { Load(id); throw new Exception("accepted corruption " + index); }
            catch (InvalidDataException) { Check(store.Load().SequenceEqual(copy), "no overwrite"); }
        }
        store.Write(data.Take(data.Length - 1).ToArray());
        try { Load(id); throw new Exception("accepted incomplete morning"); }
        catch (InvalidDataException) { Check(store.Load().Length == data.Length - 1, "truncated"); }
        store.Write(data);
        Check(Load(id).Opening.Preferred("guest") == "staff", "restored");
    }

    private static void Legacy()
    {
        var id = Guid.NewGuid();
        var store = Store(id);
        Check(store.Load() == null, "empty slot");
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(1);
        w.Write(fp);
        w.Write(id.ToByteArray());
        w.Write(1L);
        w.Write((byte)BusinessPhase.Preparing);
        w.Write(1000L);
        w.Write(0);
        store.Write(stream.ToArray());
        var b = Load(id);
        Check(!b.UsesProgression && b.Opening == null, "legacy 1");
        b.Open(b.Generation, 2, true);
        b = Load(id);
        Check(!b.UsesProgression && b.Floor.Opening == null && b.PurchaseDay == 1 &&
            BitConverter.ToInt32(Store(id).Load(), 0) == 2, "legacy purchase");
    }

    private static void PlayerRecord(string path)
    {
        var id = Guid.ParseExact(Path.GetFileNameWithoutExtension(path), "N");
        var fingerprint = new DirectoryInfo(Path.GetDirectoryName(path)).Name;
        BusinessSave Read() => new BusinessSave(root, StudioStorage.ResolveDataFile, fingerprint, id,
            (seed, seats, capacity) => ServiceRecordsChecks.Floor(seed, capacity), false);
        var b = Read();
        Check(!b.UsesProgression && b.History.Count == 4 && b.Balance == 12930 &&
            b.History.Sum(d => d.Sales) == 13780 && b.PurchaseDay == 2, "9-G totals");
        var visits = b.History.SelectMany(d => d.Visits).Select(v => (v.Id, v.Employee, v.Paid)).ToArray();
        b.PrepareNext(b.Generation);
        b.Open(b.Generation, 4);
        b = Read();
        Check(b.Floor.Opening == null && b.History.SelectMany(d => d.Visits)
            .Select(v => (v.Id, v.Employee, v.Paid)).SequenceEqual(visits), "9-G next day");
    }

    public static string Run(string directory, string legacy)
    {
        root = directory;
        Legacy();
        if (!string.IsNullOrEmpty(legacy)) PlayerRecord(legacy);
        var id = Guid.NewGuid();
        var b = Load(id, true);
        for (int day = 1; day <= 5; day++)
        {
            Check(b.Opening.Day == day && b.UsesProgression, "morning");
            var morning = b.Opening;
            b.Open(b.Generation, 2, day == 2);
            var f = b.Floor;
            Check(f.ChangeMode(f.Revision, ServiceMode.Automatic), "mode");
            Check(f.Advance(f.Revision) && f.Advance(f.Revision), "in service");
            b = Load(id);
            f = b.Floor;
            Check(f.Opening == b.Opening && f.Opening.Day == day && f.Occupied.Any(), "resume");
            while (!f.Finished) Check(f.Advance(f.Revision), "advance");
            b = Load(id);
            Check(b.History.Count == day - 1 && b.Floor.Finished, "before posting");
            var result = b.Close(b.Generation);
            b = Load(id);
            Check(b.Close(b.Generation).Closing == result.Closing && b.Opening.Day == day &&
                b.History.Count == day, "posted once");
            Check(b.Opening.Preferred("guest") == morning.Preferred("guest") &&
                b.Opening.Skilled("staff", "A") == morning.Skilled("staff", "A"), "unchanged until next day");
            var stats = new ServiceRecords(b.History, day).Employees["staff"];
            Check(stats.Completed == 2 * day, "experience");
            b.PrepareNext(b.Generation);
            b = Load(id);
            Check(b.Opening.Day == day + 1 && b.Opening.Skilled("staff", "A") == (stats.Satisfied >= 3) &&
                (b.Opening.Preferred("guest") == "staff") == (stats.SatisfiedDays.Count >= 3), "next morning");
        }
        var timer = Stopwatch.StartNew();
        b = Load(id);
        timer.Stop();
        Check(b.Opening.RegularSince("guest") == 3 && b.Opening.Skilled("staff", "A"), "growth and regular");
        Corrupt(id);
        return $"PASS {checks} checks. 5 days: {new FileInfo(b.PathName).Length} bytes, reload={timer.Elapsed.TotalMilliseconds:F2}ms, 9-G={!string.IsNullOrEmpty(legacy)}";
    }
}
