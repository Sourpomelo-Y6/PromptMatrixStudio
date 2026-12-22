using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal enum BusinessPhase : byte { Preparing, Serving, Posted }

    // The current floor journal and all posted days share a single commit point.
    internal sealed partial class BusinessSave
    {
        private readonly FloorStorage file;
        private readonly Func<uint, int, int, ManualFloor> factory;
        private readonly DailyLedger book = new DailyLedger();
        private readonly List<byte[]> journals = new List<byte[]>();
        private readonly List<OpeningConditions> mornings = new List<OpeningConditions>();
        private byte[] active;
        private const int PlannedRule = 4;
        private readonly string[] roster;
        private uint arrivalSeed;
        private ArrivalBlock block;
        private readonly List<ArrivalPlan> plans = new List<ArrivalPlan>();
        public IReadOnlyList<ArrivalPlan> Plans => plans.AsReadOnly();
        public ArrivalPlan CurrentPlan => plans.Count == 0 ? null : plans[plans.Count - 1];
        public int RuleVersion { get; private set; }
        public bool UsesProgression => RuleVersion != 0;
        public OpeningConditions Opening => UsesProgression ? mornings[mornings.Count - 1] : null;
        private OpeningConditions NextMorning() => new OpeningConditions(new ServiceRecords(History, History.Count));
        public Guid Id { get; }
        public long Generation { get; private set; }
        public BusinessPhase Phase { get; private set; }
        public ManualFloor Floor { get; private set; }
        public long Balance => book.Balance;
        public int? PurchaseDay { get; private set; }
        public DailyCosts Quote(bool buy) => book.Quote(buy);
        public DailyCosts CurrentCosts => Floor == null ? Quote(false) : book.CurrentCosts;
        public IReadOnlyList<DailyResult> History => book.History;
        public string Notice => file.Notice;
        public bool ReloadRequired => file.Uncertain || Floor?.ReloadRequired == true;
        internal string PathName => file.PathName;

        // Pass StudioStorage.DataDirectory and StudioStorage.ResolveDataFile at the host boundary.
        internal BusinessSave(string directory, Func<string, string> resolve, string fingerprint,
            Guid id, Func<uint, int, int, ManualFloor> factory, bool create,
            IEnumerable<string> arrivalRoster = null, uint? newArrivalSeed = null)
        {
            if (id == Guid.Empty) throw new ArgumentException(nameof(id));
            Id = id;
            roster = arrivalRoster?.ToArray();
            if (newArrivalSeed.HasValue && (!create || roster == null))
                throw new ArgumentException(nameof(newArrivalSeed));
            this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
            file = new FloorStorage(resolve(Path.Combine(directory, "Businesses")), fingerprint, id);
            if (resolve(file.PathName) != file.PathName || resolve(file.Mirror) != file.Mirror ||
                resolve(file.PathName + ".lock") != file.PathName + ".lock")
                throw new InvalidDataException("経営保存先が一致しません。");
            var bytes = file.Load();
            if (create)
            {
                if (bytes != null) throw new IOException("既存の経営を上書きできません。");
                // Opt in only for the planned-day path. The existing Unity entry stays on format 3.
                RuleVersion = newArrivalSeed.HasValue ? PlannedRule : OpeningConditions.RuleVersion;
                arrivalSeed = newArrivalSeed.GetValueOrDefault();
                Save(BusinessPhase.Preparing);
            }
            else
            {
                if (bytes == null) throw new FileNotFoundException("経営記録がありません。");
                try { Restore(bytes); }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException ||
                    e is FormatException || e is OverflowException)
                {
                    throw new InvalidDataException("経営記録を再現できません。", e);
                }
            }
        }

        private static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("経営記録と営業結果が一致しません。");
        }

        private void Check(long generation)
        {
            if (ReloadRequired || generation != Generation)
                throw new IOException("経営記録を再読込してください。");
        }

        private ManualFloor NewFloor(int seats, bool buy)
        {
            Require(seats >= 2 && seats <= 4);
            var costs = Quote(buy);
            Require(costs.Shortfall(Balance) == 0);
            var floor = factory(book.NextSeed, seats, costs.Capacity);
            Require(floor.WaitingCapacity == costs.Capacity && floor.WaitingPatience == 4);
            Require(floor.SeatCount == seats && floor.DaySeed == book.NextSeed && floor.Revision == 0 &&
                !floor.Finished && !floor.ReloadRequired);
            if (RuleVersion == PlannedRule)
            {
                Require(CurrentPlan.Day == book.NextDay);
                floor = floor.WithPlan(CurrentPlan, roster);
            }
            if (UsesProgression) floor.SetOpening(Opening, RuleVersion);
            return floor;
        }

        public void Open(long generation, int seats, bool buy = false)
        {
            Check(generation);
            Require(Phase == BusinessPhase.Preparing);
            if (buy && (PurchaseDay.HasValue || Quote(true).Shortfall(Balance) != 0))
                throw new InvalidOperationException("購入済み、または待合の購入資金が不足しています。");
            var floor = NewFloor(seats, buy);
            floor.Attach(new Journal(this, floor, null));
            Save(BusinessPhase.Serving, seats, buy: buy);
            book.Open(floor, buy);
            Floor = floor;
        }

        public DailyResult Close(long generation)
        {
            Check(generation);
            if (Phase == BusinessPhase.Posted) return History[History.Count - 1];
            Require(Phase == BusinessPhase.Serving);
            return book.Close(Floor, result =>
            {
                Save(BusinessPhase.Posted, Floor.SeatCount, active, result);
                journals.Add(active);
            });
        }

        public void PrepareNext(long generation)
        {
            Check(generation);
            if (Phase == BusinessPhase.Preparing) return;
            Require(Phase == BusinessPhase.Posted);
            Save(BusinessPhase.Preparing);
            Floor = null;
            active = null;
        }

        private sealed class Journal : IFloorStorage
        {
            private readonly BusinessSave owner;
            private readonly ManualFloor floor;
            private byte[] initial;
            public Journal(BusinessSave owner, ManualFloor floor, byte[] initial)
            {
                this.owner = owner;
                this.floor = floor;
                this.initial = initial;
            }
            public string Fingerprint => owner.file.Fingerprint;
            public string Notice => owner.Notice;
            public bool Uncertain => owner.file.Uncertain;
            public byte[] Load()
            {
                var bytes = initial;
                initial = null;
                return bytes;
            }
            public void Write(byte[] payload)
            {
                Require(owner.Floor == floor && owner.Phase == BusinessPhase.Serving && !Uncertain);
                owner.Save(BusinessPhase.Serving, floor.SeatCount, payload);
                owner.active = payload;
            }
        }

        // Compare canonical bytes from replay. Never allocate collections from untrusted counts.
        private static void Verify(BinaryReader r, Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            write(w);
            Require(r.ReadBytes(checked((int)stream.Length)).SequenceEqual(stream.ToArray()));
        }

        private void WriteVisits(BinaryWriter w, DailyResult result)
        {
            w.Write(result.Visits.Count);
            foreach (var v in result.Visits)
            {
                w.Write(v.Id.ToByteArray());
                w.Write(v.Guest);
                w.Write((byte)v.Status);
                w.Write(v.Employee ?? "");
                w.Write(v.Paid ?? -1);
                w.Write(v.Satisfaction ?? -1);
                if (RuleVersion >= OpeningConditions.Growth)
                {
                    w.Write(v.RecommendedEmployee ?? "");
                    w.Write((byte)v.Reason);
                    w.Write(v.SkilledInteraction ?? "");
                }
                if (RuleVersion >= OpeningConditions.Regulars)
                {
                    w.Write(v.PreferredEmployee ?? "");
                    w.Write((byte)v.Fallback);
                }
                w.Write(v.Actions.Count);
                foreach (var action in v.Actions)
                {
                    w.Write(action.Id);
                    w.Write(action.Count);
                }
            }
        }

        private ArrivalBlock BlockFor(int day)
        {
            if (day == 1) return new ArrivalBlock(arrivalSeed);
            return day == block.FirstDay + 10 ? block.Next() : block;
        }

        private static void WritePlan(BinaryWriter w, ArrivalPlan plan)
        {
            w.Write(plan.Day);
            w.Write((byte)plan.Kind);
            w.Write(plan.Times.Count);
            for (int i = 0; i < plan.Times.Count; i++)
            {
                w.Write(plan.Times[i]);
                w.Write(plan.Guests[i]);
            }
        }

        private static void WriteBlock(BinaryWriter w, ArrivalBlock value)
        {
            w.Write(value.FirstDay);
            foreach (var kind in value.Days) w.Write((byte)kind);
        }

        private void WriteDay(BinaryWriter w, int day, int seats, byte[] bytes, DailyResult result)
        {
            w.Write(day);
            w.Write(seats);
            if (UsesProgression) mornings[day - 1].Write(w);
            if (RuleVersion == PlannedRule) WritePlan(w, plans[day - 1]);
            w.Write(bytes?.Length ?? 0);
            if (bytes != null) w.Write(bytes);
            if (result == null) return;
            w.Write(result.Opening);
            w.Write(result.Sales);
            w.Write(result.Expenses);
            w.Write(result.Closing);
            if (UsesProgression) WriteVisits(w, result);
        }

        private void Save(BusinessPhase phase, int seats = 0, byte[] bytes = null, DailyResult result = null, bool buy = false)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            int? purchased = buy ? book.NextDay : PurchaseDay;
            var next = UsesProgression && phase == BusinessPhase.Preparing ? NextMorning() : null;
            var nextBlock = RuleVersion == PlannedRule && next != null ? BlockFor(next.Day) : block;
            var pending = next == null ? null : nextBlock?.Plan(next, roster, History);
            w.Write(RuleVersion == PlannedRule ? 4 : UsesProgression ? 3 : purchased.HasValue ? 2 : 1);
            w.Write(file.Fingerprint);
            w.Write(Id.ToByteArray());
            w.Write(checked(Generation + 1));
            w.Write((byte)phase);
            w.Write(result?.Closing ?? Balance);
            w.Write(History.Count + (result == null ? 0 : 1));
            if (UsesProgression)
            {
                w.Write(purchased ?? 0);
                w.Write(RuleVersion);
                w.Write(OpeningConditions.StartDay);
                if (RuleVersion == PlannedRule)
                {
                    w.Write(arrivalSeed);
                    WriteBlock(w, nextBlock);
                }
            }
            else if (purchased.HasValue) w.Write(purchased.Value);
            for (int i = 0; i < History.Count; i++)
                WriteDay(w, i + 1, History[i].Seats, journals[i], History[i]);
            if (phase != BusinessPhase.Preparing)
                WriteDay(w, book.NextDay, seats, bytes, result);
            next?.Write(w);
            if (pending != null) WritePlan(w, pending);
            file.Write(stream.ToArray());
            if (pending != null)
            {
                block = nextBlock;
                plans.Add(pending);
            }
            if (next != null) mornings.Add(next);
            PurchaseDay = purchased;
            Generation++;
            Phase = phase;
        }

        private void RestoreMorning(BinaryReader r)
        {
            var morning = NextMorning();
            Verify(r, morning.Write);
            if (RuleVersion == PlannedRule)
            {
                block = BlockFor(morning.Day);
                var plan = block.Plan(morning, roster, History);
                Verify(r, w => WritePlan(w, plan));
                plans.Add(plan);
            }
            mornings.Add(morning);
        }

        private void Restore(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            int version = r.ReadInt32();
            Require((version == 1 || version == 2 || version == 3 || version == 4) && r.ReadString() == file.Fingerprint &&
                new Guid(r.ReadBytes(16)) == Id);
            Generation = r.ReadInt64();
            Phase = (BusinessPhase)r.ReadByte();
            long balance = r.ReadInt64();
            int count = r.ReadInt32();
            Require(Enum.IsDefined(typeof(BusinessPhase), Phase) && count >= 0 &&
                count <= bytes.Length / 12 && (Phase != BusinessPhase.Posted || count > 0));
            long expected = 1;
            int days = count + (Phase == BusinessPhase.Serving ? 1 : 0);
            byte[] savedBlock = null;
            if (version >= 3)
            {
                int purchase = r.ReadInt32();
                RuleVersion = r.ReadInt32();
                Require(purchase >= 0 && purchase <= days &&
                    (version == 4 ? RuleVersion == PlannedRule && roster != null :
                        RuleVersion >= OpeningConditions.RecordsOnly && RuleVersion <= OpeningConditions.RuleVersion) &&
                    r.ReadInt32() == OpeningConditions.StartDay);
                if (version == 4)
                {
                    arrivalSeed = r.ReadUInt32();
                    savedBlock = r.ReadBytes(sizeof(int) + 10);
                }
                if (purchase > 0) PurchaseDay = purchase;
            }
            else if (version == 2)
            {
                PurchaseDay = r.ReadInt32();
                Require(PurchaseDay > 0 && PurchaseDay <= days);
            }
            for (int i = 0; i < days; i++)
            {
                Require(r.ReadInt32() == book.NextDay);
                bool buy = PurchaseDay == book.NextDay;
                int seats = r.ReadInt32();
                if (UsesProgression) RestoreMorning(r);
                var floor = NewFloor(seats, buy);
                int length = r.ReadInt32();
                Require(length >= 0 && length <= bytes.Length - r.BaseStream.Position);
                var payload = length == 0 ? null : r.ReadBytes(length);
                uint seed = book.NextSeed;
                book.Open(floor, buy);
                floor.Attach(new Journal(this, floor, payload));
                Require(floor.DaySeed == seed);
                expected += 1L + floor.Generation;
                if (i < count)
                {
                    Require(floor.Finished);
                    var result = book.Close(floor);
                    Require(result.Opening == r.ReadInt64() && result.Sales == r.ReadInt64() &&
                        result.Expenses == r.ReadInt64() && result.Closing == r.ReadInt64());
                    if (UsesProgression) Verify(r, w => WriteVisits(w, result));
                    journals.Add(payload);
                    expected += i == count - 1 && Phase == BusinessPhase.Posted ? 1 : 2;
                }
                if (i == days - 1 && Phase != BusinessPhase.Preparing)
                {
                    Floor = floor;
                    active = payload;
                }
            }
            if (UsesProgression && Phase == BusinessPhase.Preparing) RestoreMorning(r);
            if (savedBlock != null)
            {
                using var blockReader = new BinaryReader(new MemoryStream(savedBlock));
                Verify(blockReader, w => WriteBlock(w, block));
            }
            Require(expected == Generation && balance == Balance && r.BaseStream.Position == bytes.Length);
        }
    }
}
