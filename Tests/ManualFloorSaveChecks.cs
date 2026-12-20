using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using PromptMatrixGame.Rules;

public static class ManualFloorSaveChecks
{
    private static string root;
    private static readonly string manifest = new string('a', 64);
    private static int checks;
    private static bool wrongAsset;

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static NormalPlaySessionV3 Start(string employee, string guest, string initial, uint seed) =>
        new NormalPlaySessionV3(new[] { "A", "B" }, initial, true, seed, (i, a, r) => true,
            (i, a, r, n) => new NormalPlayAsset((wrongAsset ? "bad" : employee) + i + a + r + n,
                "mock.png", "台詞", "描写"));

    private static FloorStorage Store(string slot) => new FloorStorage(Path.Combine(root, slot), manifest);
    private static ManualFloor Open(string slot, int seats = 2, uint seed = 2, int close = 5)
    {
        var f = new ManualFloor(new[] { "1", "2", "3", "4" }, new[] { "A", "B" }, Start,
            seed, seats, close, 4, 4, new[] { 0, 0, 0, 0, 2, 4 });
        f.Attach(Store(slot));
        return f;
    }

    private static ManualFloor Seated(string slot, int seats = 2)
    {
        var f = Open(slot, seats);
        Check(f.Advance(0), "arrivals");
        for (int i = 1; i <= seats; i++)
            Check(f.Seat(f.Revision, f.Queue.First().Id, i, i.ToString(), "A"), "seat");
        return f;
    }

    private static void Choose(ManualFloor f)
    {
        foreach (var v in f.Occupied)
            Check(f.Reserve(f.Revision, v.Id, NormalPlayRulesV2.Match), "reserve");
    }

    private static void Invalid(Action action, string label)
    {
        try { action(); }
        catch (InvalidDataException) { checks++; return; }
        throw new Exception(label);
    }

    private static void Mixed()
    {
        var f = Seated("mixed");
        var a = f.Visits[0].Id;
        var b = f.Visits[1].Id;
        Check(f.Reserve(f.Revision, a, NormalPlayRulesV2.Match), "pending");
        f = Open("mixed", seed: 999);
        Check(f.Generation == 3 && f.Time == 1 && f.Visits[0].Id == a && f.Visits[0].Reservation == null &&
            f.Visits[0].State.Seed == 2 && f.Queue.Count() == 2 && f.Remaining(f.Queue.First()) == 3, "reopen seat");
        Check(!f.Seat(f.Revision, f.Queue.First().Id, 2, "1", "A"), "occupied");
        Choose(f);
        Check(f.Advance(f.Revision), "first");
        Check(f.Read(f.Revision, a), "first read");
        f = Open("mixed");
        Check(f.Visits[0].Phase == PlayPhaseV3.Ready && f.Visits[1].Phase == PlayPhaseV3.Unread &&
            !f.Advance(f.Revision) && f.Read(f.Revision, b), "mixed reads");
        Check(f.Reserve(f.Revision, a, "B", true) && f.Reserve(f.Revision, b, NormalPlayRulesV2.Match)
            && f.Advance(f.Revision), "switch");
        var seed = f.Visits[1].State.Seed;
        f = Open("mixed");
        Check(f.Time == 3 && f.Visits[0].History.Last().Kind == EntryKindV3.Switch &&
            f.Visits[0].Phase == PlayPhaseV3.Unread && f.Visits[1].State.Seed == seed &&
            f.Queue.Count() == 3 && f.Remaining(f.Queue.First()) == 1, "switch restored");
        Check(f.Read(f.Revision, b) && f.ConfirmEnd(f.Revision, b), "bill");
        f = Open("mixed");
        Check(f.Sales == 0 && f.Visits[1].Score.Fee > 0 && !f.Finished, "pending fee");
        var store = Store("mixed");
        var before = File.ReadAllBytes(store.PathName);
        int generation = f.Generation;
        using (File.Open(store.PathName, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(f.Settle(f.Revision, b) == null && !f.ReloadRequired && f.Error != null, "locked payment");
        Check(f.Generation == generation && f.Sales == 0 && before.SequenceEqual(File.ReadAllBytes(store.PathName)),
            "failed payment rolled back");
        int fee = f.Settle(f.Revision, b).Paid.Value;
        f = Open("mixed");
        Check(f.Settle(0, b).Paid == fee && f.Sales == fee && f.Completed == 1 &&
            f.Generation == generation + 1 && f.Occupied.Single().Id == a && !f.CanSeat, "receipt replay");
        Check(f.Read(f.Revision, a) && f.CanSeat, "read after partial checkout");
        var c = f.Queue.First().Id;
        Check(f.Seat(f.Revision, c, 2, "2", "A") && f.ConfirmEnd(f.Revision, c) &&
            f.Settle(f.Revision, c).Paid == 0, "cancel replacement");
        f = Open("mixed");
        Check(f.Sales == fee && f.Completed == 1 && f.Visits[2].Status == VisitStatus.Cancelled &&
            f.Settle(0, b).Paid == fee && f.Visits[2].Paid == 0, "cancel replay");
        wrongAsset = true;
        try { Invalid(() => Open("mixed"), "changed asset"); }
        finally { wrongAsset = false; }
        Invalid(() => Open("mixed", close: 6), "changed hours");
    }

    private static void Faults()
    {
        var f = Seated("fault");
        var other = Open("fault");
        var s = Store("fault");
        var first = f.Visits.First();
        Choose(f);
        using (File.Open(s.PathName + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(!f.Advance(f.Revision) && f.Time == 1 && first.State.Turns == 0 &&
                first.Reservation != null && !f.ReloadRequired, "writer contention");
        Check(f.Advance(f.Revision) && first.Phase == PlayPhaseV3.Unread, "retry");
        Choose(other);
        Check(!other.Advance(other.Revision) && other.ReloadRequired && other.Time == 1 &&
            !other.Reserve(other.Revision, first.Id, null), "concurrent writer");
        Check(File.ReadAllBytes(s.PathName).SequenceEqual(File.ReadAllBytes(s.Mirror)), "mirror");
        File.WriteAllText(s.PathName + ".orphan.tmp", "ignored");
        File.WriteAllText(s.PathName, "broken");
        f = Open("fault");
        Check(f.Time == 2 && f.RecoveryNotice != null && f.Visits[0].Id == first.Id &&
            f.Read(f.Revision, first.Id), "recover");
        Check(File.ReadAllBytes(s.PathName).SequenceEqual(File.ReadAllBytes(s.Mirror)), "repaired");
        File.Delete(s.PathName);
        Check(Open("fault").Generation == f.Generation, "missing primary");
        File.WriteAllText(s.Mirror, "broken");
        Invalid(() => Open("fault"), "both lost");
        Check(!File.Exists(s.PathName) && File.ReadAllText(s.Mirror) == "broken", "preserve corruption");
    }

    private static void MirrorFailure()
    {
        var f = Seated("mirror");
        var s = Store("mirror");
        Choose(f);
        var id = f.Visits[0].Id;
        Check(f.Advance(f.Revision) && f.Read(f.Revision, id) && f.ConfirmEnd(f.Revision, id), "prepare payment");
        using (File.Open(s.Mirror, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(f.Settle(f.Revision, id)?.Paid > 0 && f.RecoveryNotice != null, "mirror blocked");
        var paid = File.ReadAllBytes(s.PathName);
        var next = Open("mirror");
        Check(next.Completed == 1 && next.Sales == f.Sales && next.RecoveryNotice != null, "primary committed");
        File.Copy(s.Mirror, s.PathName, true);
        Invalid(() => Open("mirror"), "reject old primary and mirror");
        File.WriteAllText(s.PathName, "broken");
        Invalid(() => Open("mirror"), "reject outdated unpaid backup");
        File.WriteAllBytes(s.PathName, paid);
        Check(next.Read(next.Revision, next.Visits[1].Id) && next.RecoveryNotice == null, "refresh backup");
        File.Delete(s.PathName);
        Check(Open("mirror").Sales == f.Sales, "recover refreshed payment");
    }

    private static void LongDay(string slot, bool restart)
    {
        var f = Seated(slot, 4);
        while (!f.Finished)
        {
            Choose(f);
            Check(f.Advance(f.Revision), "four seats tick");
            if (restart) f = Open(slot, 4);
            foreach (var id in f.Occupied.Select(v => v.Id).ToArray())
            {
                Check(f.Read(f.Revision, id), "four seats read");
                if (restart) f = Open(slot, 4);
                if (f.Occupied.Single(v => v.Id == id).Phase != PlayPhaseV3.Finished) continue;
                Check(f.Settle(f.Revision, id)?.Paid > 0, "four seats settle");
                if (restart) f = Open(slot, 4);
            }
        }
        Check(f.Time == 5 && f.Completed == 4 && f.Visits.Count == 6 && f.Visits.Skip(4).All(v =>
            v.Status == VisitStatus.Closing) && f.Visits.Take(4).All(v => v.State.Turns == 10), "after close");
        var final = Open(slot, 4);
        Check(final.Finished && !final.Advance(final.Revision) && final.Sales == f.Sales, "final resume");
    }

    private static void Tamper()
    {
        var s = Store("restart");
        var good = File.ReadAllBytes(s.PathName);
        // Recompute the checksum so these cases exercise replay, not only corruption detection.
        foreach (int offset in new[] { 0, 4, 9, good.Length - 36, good.Length - 40, good.Length - 44 })
        {
            var bytes = (byte[])good.Clone();
            bytes[offset] ^= 1;
            using var hash = SHA256.Create();
            hash.ComputeHash(bytes, 0, bytes.Length - 32).CopyTo(bytes, bytes.Length - 32);
            File.WriteAllBytes(s.PathName, bytes);
            File.WriteAllBytes(s.PathName + ".lock", bytes.Skip(bytes.Length - 32).ToArray());
            Invalid(() => Open("restart", 4), "invalid metadata or ledger");
        }
        File.WriteAllBytes(s.PathName, good);
        File.WriteAllBytes(s.PathName + ".lock", good.Skip(good.Length - 32).ToArray());
    }

    public static void Run(string directory)
    {
        root = directory;
        checks = 0;
        Mixed();
        Faults();
        MirrorFailure();
        LongDay("baseline", false);
        LongDay("restart", true);
        var x = Open("baseline", 4);
        var y = Open("restart", 4);
        Check(x.Generation == y.Generation && x.Sales == y.Sales, "same ledger");
        for (int i = 0; i < 4; i++)
        {
            var a = x.Visits[i];
            var b = y.Visits[i];
            Check(a.Paid == b.Paid && a.State.Seed == b.State.Seed && a.History.Select(e => e.Action.Asset.CandidateId)
                .SequenceEqual(b.History.Select(e => e.Action.Asset.CandidateId)), "same outcomes");
        }
        Tamper();
        Console.WriteLine($"4 seats: generation={y.Generation}, sales={y.Sales}");
        Console.WriteLine($"Floor save passed {checks} checks");
    }
}
