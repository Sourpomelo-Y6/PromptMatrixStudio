using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class BusinessSaveChecks
{
    private static int checks;
    private static string root;
    private static readonly string fp = new string('c', 64);

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        checks++;
    }

    private static void Reject(Action operation)
    {
        try { operation(); }
        catch (Exception e) when (FloorStorage.FileError(e)) { checks++; return; }
        throw new Exception("Expected failure");
    }

    private static ManualFloor Factory(uint seed, int seats) =>
        new ManualFloor(new[] { "a", "b" }, new[] { "guest" },
            (s, g, i, n) => new NormalPlaySessionV3(new[] { "A" }, i, true, n,
                (a, b, c) => b == NormalPlayRulesV2.Match,
                (a, b, c, d) => new NormalPlayAsset("mock", "mock.png", "台詞", "描写")),
            seed, seats, close: 3, schedule: new[] { 0 }, interactions: new[] { "A" });

    private static BusinessSave Load(Guid id, bool create = false, string fingerprint = null) =>
        new BusinessSave(root, StudioStorage.ResolveDataFile, fingerprint ?? fp, id, (seed, seats, capacity) => Factory(seed, seats), create);

    private static string Compare(bool restart)
    {
        var id = Guid.NewGuid();
        var b = Load(id, true);
        ManualFloor Step(bool ok)
        {
            Check(ok, b.Floor?.Error ?? "step");
            if (restart)
            {
                var next = Load(id);
                Check(next.Generation == b.Generation && next.Balance == b.Balance &&
                    next.Phase == b.Phase && next.History.Count == b.History.Count &&
                    next.Floor?.Sales == b.Floor?.Sales && next.Floor?.SeatCount == b.Floor?.SeatCount, "restore");
                if (b.Floor != null)
                    Check(b.Floor.Visits.Select(v => (v.Id,v.Status,v.Phase,v.Paid)).SequenceEqual(
                        next.Floor.Visits.Select(v => (v.Id,v.Status,v.Phase,v.Paid))), "visits");
                b = next;
            }
            return b.Floor;
        }

        for (int day = 1; day <= 3; day++)
        {
            Step(true);
            b.Open(b.Generation, day + 1);
            var f = Step(true);
            f = Step(f.Advance(f.Revision));
            var visit = f.Queue.Single().Id;
            f = Step(f.Seat(f.Revision, visit, 1, "a", "A"));
            Check(f.Reserve(f.Revision, visit, NormalPlayRulesV2.Match), "reserve");
            f = Step(f.Advance(f.Revision));
            Check(f.Occupied.Single().Phase == PlayPhaseV3.Unread, "unread");
            f = Step(f.Read(f.Revision, visit));
            f = Step(f.ConfirmEnd(f.Revision, visit));
            f = Step(f.Settle(f.Revision, visit) != null);
            f = Step(f.Advance(f.Revision));
            Check(f.Finished, "finished");
            long before = b.Generation;
            var result = b.Close(before);
            Step(true);
            Check(b.Close(b.Generation).Visits.Single().Id == visit && b.Balance == result.Closing &&
                b.Generation == before + 1 && b.History.Count == day, "post once");
            Reject(() => b.Close(before));
            b.PrepareNext(b.Generation);
            Step(true);
            b.PrepareNext(b.Generation);
            Check(b.Generation == before + 2 && b.Floor == null, "next once");
        }
        return string.Join(",", Load(id).History.Select(d => $"{d.Day}/{d.Sales}/{d.Closing}"));
    }

    private static string LongRun()
    {
        var b = Load(Guid.NewGuid(), true);
        var timer = new System.Diagnostics.Stopwatch();
        for (int i = 1; i <= 30; i++)
        {
            b.Open(b.Generation, 2);
            var f = b.Floor;
            for (int j = 0; j < 3; j++) Check(f.Advance(f.Revision, true), "quiet");
            timer.Restart();
            b.Close(b.Generation);
            timer.Stop();
            b.PrepareNext(b.Generation);
        }
        double write = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        b = Load(b.Id);
        timer.Stop();
        Check(b.Balance == -8000 && b.History.Count == 30, "30 days");
        var metrics = $"30 days: {new FileInfo(b.PathName).Length} bytes, post={write:F2}ms, load={timer.Elapsed.TotalMilliseconds:F2}ms";
        // Save valid outer checksums around inconsistent financial records.
        var store = new FloorStorage(Path.Combine(root, "Businesses"), fp, b.Id);
        var data = store.Load();
        byte[] valid = (byte[])data.Clone();
        using var r = new BinaryReader(new MemoryStream(data));
        r.ReadInt32();
        r.ReadString();
        r.ReadBytes(16);
        int generation = (int)r.BaseStream.Position;
        foreach (int index in new[] { generation, generation + 9, generation + 21, data.Length - 1 })
        {
            var modified = (byte[])valid.Clone();
            modified[index] ^= 1;
            store.Write(modified);
            Reject(() => Load(b.Id));
        }
        return metrics;
    }

    private static void InterruptedReplace()
    {
        var b = Load(Guid.NewGuid(), true);
        b.Open(b.Generation, 2);
        var f = b.Floor;
        while (!f.Finished) Check(f.Advance(f.Revision, true), "close clock");
        var p = b.PathName;
        byte[] before = File.ReadAllBytes(p);
        b.Close(b.Generation);
        byte[] after = File.ReadAllBytes(p);
        File.WriteAllBytes(p + ".lock", new byte[] { 1 });
        File.WriteAllBytes(p + ".bak", before);
        File.WriteAllBytes(p, before);
        var pending = Load(b.Id);
        Check(pending.Phase == BusinessPhase.Serving && pending.Floor.Finished &&
            pending.Balance == 1000, "before replace");
        File.WriteAllBytes(p, after);
        var posted = Load(b.Id);
        Check(posted.Notice != null && posted.Phase == BusinessPhase.Posted &&
            posted.Close(posted.Generation).Closing == 700, "after replace");
        Reject(() => pending.Close(pending.Generation));
        posted.PrepareNext(posted.Generation);
        var next = Load(b.Id);
        Check(next.History.Count == 1 && next.Balance == 700 && next.Notice == null, "mirror refreshed");
    }

    private static void Intervention()
    {
        var b = Load(Guid.NewGuid(), true);
        b.Open(b.Generation, 2);
        var f = b.Floor;
        Check(f.ChangeMode(f.Revision, ServiceMode.Automatic) && f.Run(f.Revision) &&
            f.Pump() && f.Pump(), "seat automatically");
        var id = f.Occupied.Single().Id;
        Check(f.Intervene(f.Revision, id) && f.Reserve(f.Revision, id, NormalPlayRulesV2.Match) &&
            f.Advance(f.Revision), "intervention");
        f = Load(b.Id).Floor;
        var v = f.Occupied.Single();
        Check(v.Id == id && v.Intervening && v.Phase == PlayPhaseV3.Unread &&
            !f.Running && f.Read(f.Revision, id), "resume unread");
    }

    public static string Run(string path)
    {
        root = path;
        var legacy = new FloorStorage(root, fp);
        var original = Factory(2, 2);
        original.Attach(legacy);
        Check(original.Advance(original.Revision), "legacy");
        var old = File.ReadAllBytes(legacy.PathName);
        string baseline = Compare(false);
        Check(baseline == Compare(true), "three days");
        var id = Guid.NewGuid();
        var b = Load(id, true);
        Reject(() => Load(id, true));
        Reject(() => Load(id, false, new string('a', 64)));
        var stale = Load(id);
        b.Open(b.Generation, 4);
        Reject(() => stale.Open(stale.Generation, 2));
        Check(stale.ReloadRequired, "stale");
        stale = Load(id);
        var f = b.Floor;
        Check(f.ChangeMode(f.Revision, ServiceMode.Automatic) && f.Run(f.Revision), "automatic");
        Check(!stale.Floor.Advance(stale.Floor.Revision) && stale.ReloadRequired, "stale operation");
        for (int i = 0; !f.Finished && i < 40; i++) Check(f.Pump(), "pump");
        b = Load(id);
        Check(b.Floor.Finished && b.Floor.Sales == f.Sales && f.Sales > 0, "auto restore");
        string p = b.PathName;
        using (File.Open(p + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Reject(() => b.Close(b.Generation));
        Check(b.History.Count == 0 && b.Balance == 1000, "post blocked");
        b.Close(b.Generation);
        using (File.Open(p + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Reject(() => b.PrepareNext(b.Generation));
        Check(Load(id).Phase == BusinessPhase.Posted, "transition blocked");
        byte[] previous = File.ReadAllBytes(p);
        b.PrepareNext(b.Generation);
        File.WriteAllBytes(p, new byte[] { 1 });
        b = Load(id);
        Check(b.Notice != null && b.Phase == BusinessPhase.Preparing && b.Balance == 700 + f.Sales, "mirror");
        b.Open(b.Generation, 2);
        Check(File.ReadAllBytes(p).SequenceEqual(File.ReadAllBytes(p + ".bak")), "repair");
        File.WriteAllBytes(p, new byte[] { 2 });
        File.WriteAllBytes(p + ".bak", previous);
        Reject(() => Load(id));
        File.WriteAllBytes(p + ".bak", new byte[] { 3 });
        Reject(() => Load(id));
        Reject(() => Load(id, true));
        Check(old.SequenceEqual(File.ReadAllBytes(legacy.PathName)), "legacy unchanged");
        InterruptedReplace();
        Intervention();
        string metrics = LongRun();
        return $"PASS {checks} checks. Day/Sales/Closing={baseline} Auto={f.Sales} {metrics}";
    }
}
