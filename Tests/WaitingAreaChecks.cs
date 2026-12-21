using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class WaitingAreaChecks
{
    private static int checks;
    private static string root;
    private static readonly string fingerprint = new string('e', 64);
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidOperationException || FloorStorage.FileError(e))
        { checks++; return; }
        throw new Exception("Expected rejection");
    }

    private static ManualFloor Floor(uint seed, int seats, int capacity) =>
        new ManualFloor(new[] { "1", "2", "3", "4" }, new[] { "guest" },
            (s, g, i, n) => new NormalPlaySessionV3(new[] { "A" }, i, true, n,
                (a, b, c) => true, (a, b, c, d) => new NormalPlayAsset("mock", "mock.png", "台詞", "描写")),
            seed, seats, capacity: capacity, schedule: seed == 3 ? new[] { 0, 0, 1, 1, 5, 5, 5 } :
                new[] { 0, 10 });

    private static BusinessSave Load(Guid id, bool create = false) =>
        new BusinessSave(root, StudioStorage.ResolveDataFile, fingerprint, id, Floor, create);

    private static void Play(ManualFloor f, bool delay, bool full = false)
    {
        while (!f.Finished)
        {
            while (f.CanSeat)
            {
                int seat = Enumerable.Range(1, 4).First(i => f.Occupied.All(v => v.Seat != i));
                Check(f.Seat(f.Revision, f.Queue.First().Id, seat, seat.ToString(), "A"), "seat");
            }
            foreach (var v in f.Occupied)
                Check(f.Reserve(f.Revision, v.Id, NormalPlayRulesV2.Match), "reserve");
            Check(f.Advance(f.Revision), "advance " + f.Error);
            foreach (var v in f.Occupied.ToArray())
            {
                Check(f.Read(f.Revision, v.Id), "read");
                if (full && v.Number == 7)
                {
                    if (v.Phase == PlayPhaseV3.Finished)
                        Check(f.Settle(f.Revision, v.Id) != null, "full payment");
                    continue;
                }
                if (f.DaySeed == 2 && v.State.Turns < 4) continue;
                if (f.DaySeed == 3 && v.Number <= 4 && f.Time < (delay ? 9 : 6)) continue;
                Check(f.ConfirmEnd(f.Revision, v.Id) && f.Settle(f.Revision, v.Id) != null, "pay");
            }
        }
    }

    private static BusinessSave RunDays(bool buy, bool delay = false, bool full = false)
    {
        var b = Load(Guid.NewGuid(), true);
        // Two short visits on day one keeps the second morning affordable.
        b.Open(b.Generation, 4);
        Play(b.Floor, false);
        b.Close(b.Generation);
        b.PrepareNext(b.Generation);
        b = Load(b.Id);
        Check(b.Balance >= 850 && b.PurchaseDay == null, "first day");
        long generation = b.Generation;
        if (buy)
        {
            using (File.Open(b.PathName + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Reject(() => b.Open(generation, 4, true));
            Check(b.PurchaseDay == null && b.Generation == generation && b.Floor == null, "failed purchase");
        }
        b.Open(generation, 4, buy);
        Reject(() => b.Open(generation, 4, buy));
        b = Load(b.Id);
        Check(b.Floor.WaitingCapacity == (buy ? 3 : 2) && b.Floor.WaitingPatience == 4 &&
            b.CurrentCosts.Total == (buy ? 850 : 300) && b.Balance == b.History[0].Closing, "reopen");
        Play(b.Floor, delay, full);
        b = Load(b.Id);
        var busy = b.Close(b.Generation);
        Check(b.Close(b.Generation) == busy && busy.Costs.Purchase == (buy ? 500 : 0) &&
            busy.Costs.Maintenance == (buy ? 50 : 0), "one charge");
        b = Load(b.Id);
        b.PrepareNext(b.Generation);
        b = Load(b.Id);
        if (buy) Reject(() => b.Open(b.Generation, 4, true));
        Check(b.CurrentCosts.Total == (buy ? 350 : 300), "tomorrow");
        b.Open(b.Generation, 4);
        Play(b.Floor, false);
        b.Close(b.Generation);
        b = Load(b.Id);
        Check(b.PurchaseDay == (buy ? (int?)2 : null) && b.History[2].Costs.Purchase == 0 &&
            b.History[2].Costs.Capacity == (buy ? 3 : 2) && b.History[0].Expenses == 300, "ownership");
        return b;
    }

    public static string Run(string path)
    {
        root = path;
        var shortBook = new DailyLedger(849);
        Check(shortBook.Quote(true).Shortfall(849) == 1, "one yen short");
        Reject(() => shortBook.Open(Floor(2, 4, 3), true));
        shortBook.Open(Floor(2, 4, 2));
        var exact = new DailyLedger(850);
        exact.Open(Floor(2, 4, 3), true);
        Check(exact.OwnsWaitingArea && exact.CurrentCosts.Total == 850, "exact funds");
        var poor = Load(Guid.NewGuid(), true);
        poor.Open(poor.Generation, 4);
        while (!poor.Floor.Finished) Check(poor.Floor.Advance(poor.Floor.Revision, true), "no service");
        poor.Close(poor.Generation);
        poor.PrepareNext(poor.Generation);
        var prior = File.ReadAllBytes(poor.PathName);
        Reject(() => poor.Open(poor.Generation, 4, true));
        Check(prior.SequenceEqual(File.ReadAllBytes(poor.PathName)) &&
            poor.Quote(true).Shortfall(poor.Balance) == 150, "unchanged on refusal");
        poor = Load(poor.Id);
        poor.Open(poor.Generation, 4);
        Check(poor.Floor.WaitingCapacity == 2, "continue without purchase");
        var a = RunDays(false);
        var b = RunDays(true);
        var c = RunDays(true, true);
        var longVisit = RunDays(true, full: true);
        var x = a.History[1];
        var y = b.History[1];
        Check(x.Count(VisitStatus.Full) == 1 && x.Count(VisitStatus.Completed) == 6 &&
            y.Count(VisitStatus.Full) == 0 && y.Count(VisitStatus.Completed) == 7, "extra guest");
        Check(y.Sales - x.Sales == y.Visits.Last().Paid && y.Net - x.Net == y.Sales - x.Sales - 550, "busy net");
        Check(c.History[1].Count(VisitStatus.Timeout) == 3 && c.History[1].Count(VisitStatus.Completed) == 4, "expiry");
        Check(b.History[2].Net == a.History[2].Net - 50 &&
            b.Balance - a.Balance == y.Sales - x.Sales - 600, "quiet day");
        var extra = longVisit.History[1].Visits.Last().Paid;
        Check(extra > 0 && longVisit.Balance - a.Balance == extra - 600, "full duration");
        var store = new FloorStorage(Path.Combine(root, "Businesses"), fingerprint, b.Id);
        var bytes = store.Load();
        using var r = new BinaryReader(new MemoryStream(bytes));
        Check(r.ReadInt32() == 3 && r.ReadString() == fingerprint, "new format");
        r.ReadBytes(16 + 8 + 1 + 8 + 4);
        bytes[(int)r.BaseStream.Position] = 1;
        store.Write(bytes);
        Reject(() => Load(b.Id));
        return $"PASS {checks} checks. Busy sales={x.Sales}/{y.Sales}, closing={a.Balance}/{b.Balance} full={extra}/{longVisit.Balance}";
    }
}
