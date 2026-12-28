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
        private DailyLedger book = new DailyLedger();
        private readonly List<byte[]> journals = new List<byte[]>();
        private readonly List<OpeningConditions> mornings = new List<OpeningConditions>();
        private byte[] active;
        private const int PlannedRule = 4;
        private const int StaffingRule = 5;
        private const int EquipmentRule = 6;
        private const int PolicyRule = 7;
        private static Equipment Waiting(bool buy) => buy ? Equipment.WaitingArea : Equipment.None;
        private string[] eligible;
        private string[] starters;
        public bool UsesStaffing => RuleVersion == StaffingRule || UsesEquipment;
        public bool UsesEquipment => RuleVersion == EquipmentRule || UsesPolicies;
        private const int TrainingRule = 8;
        private const int CustomerRule = 9;
        private const int CampaignRule = 10;
        private const int GoalRule = 11;
        private const int PersonalityRule = 12;
        private readonly PersonalityRoster profiles;
        private const int ProfileMarker = -1901; // 19-E rosters start with a positive hire price
        internal PersonalityRoster Profiles => profiles;
        public bool UsesPersonality => RuleVersion == PersonalityRule;
        public bool UsesGoals => RuleVersion == GoalRule || UsesPersonality;
        public bool UsesCampaigns => RuleVersion == CampaignRule || UsesGoals;

        // Earlier standalone rule fixtures omit the goal module. Fail closed for format 11.
        partial void InitializeGoals(ref bool ready);
        partial void WriteGoalActions(BinaryWriter writer);
        partial void ReadGoalActions(BinaryReader reader, int lastMorning);
        partial void ReplayGoalMorning();
        private void InitializeGoalModule()
        {
            if (!UsesGoals) return;
            bool ready = false;
            InitializeGoals(ref ready);
            Require(ready);
        }

        // Keep the natural forecast inputs from the first selection, even after a manual
        // shift, purchase or hiring edit. Never persist mutable UI state or RNG state.
        private sealed class CampaignRecord
        {
            public int Seats;
            public Equipment Purchases;
            public string[] Hires;
            public CampaignPlan Plan;
        }

        private readonly List<CampaignRecord> campaigns = new List<CampaignRecord>();
        private CampaignRecord CurrentRecord => campaigns.Count == 0 ? null : campaigns[campaigns.Count - 1];
        public CampaignPlan CurrentCampaign => CurrentRecord?.Plan;
        public CampaignPlan CampaignOn(int day) => campaigns[day - 1]?.Plan;

        private CampaignRecord Calculate(ArrivalPlan natural, OpeningConditions morning, int seats,
            Equipment purchases, string[] hires, CampaignAd ad, bool participate, bool spread)
        {
            var forecast = StaffingAdvice.Create(book, StaffingPolicy.Forecast, seats,
                natural.Kind, roster, morning, purchases, hires);
            int capacity = forecast.Costs.Has(Equipment.FifthSeat) ? 5 : seats;
            var snapshot = CampaignMorning.FromHistory(arrivalSeed, natural, roster, morning,
                History, capacity, forecast);
            return new CampaignRecord
            {
                Seats = seats, Purchases = purchases, Hires = hires,
                Plan = snapshot.Preview(ad, participate, spread)
            };
        }

        private CampaignRecord Selection(int seats, WorkSchedule schedule, Equipment buy,
            CampaignAd ad, bool participate, bool spread)
        {
            Require(UsesCampaigns && Phase == BusinessPhase.Preparing && seats >= 2 && seats <= 4);
            book.Quote(schedule, buy);
            var anchor = CurrentRecord;
            return Calculate(anchor?.Plan.Natural ?? CurrentPlan, Opening, anchor?.Seats ?? seats,
                anchor?.Purchases ?? buy, anchor?.Hires ?? eligible.Where(id =>
                    !HiredOn.ContainsKey(id) && schedule.Shifts.ContainsKey(id)).ToArray(), ad, participate, spread);
        }

        public CampaignPlan PreviewCampaign(int seats, WorkSchedule schedule, Equipment buy,
            CampaignAd ad, bool participate = false, bool spread = false) =>
            Selection(seats, schedule, buy, ad, participate, spread).Plan;

        public void SaveCampaign(long generation, int seats, WorkSchedule schedule, Equipment buy,
            CampaignAd ad, bool participate = false, bool spread = false)
        {
            Check(generation);
            var record = Selection(seats, schedule, buy, ad, participate, spread);
            var issue = record.Plan.Check(Balance, book.Quote(schedule, buy).Total);
            if (issue != CampaignIssue.None)
                throw new InvalidOperationException("集客条件を再選択してください。 " + issue);
            Save(BusinessPhase.Preparing, seats, draft: schedule, draftBuy: buy, campaign: record);
        }

        private void WriteCampaign(BinaryWriter w, CampaignRecord record)
        {
            w.Write((byte)1); // calendar, pricing and draw rules
            w.Write(record != null);
            if (record == null) return;
            var plan = record.Plan;
            w.Write((byte)record.Seats);
            w.Write((byte)record.Purchases);
            foreach (var id in eligible) w.Write(record.Hires.Contains(id));
            w.Write((byte)plan.Ad);
            w.Write(plan.EventRequested);
            w.Write(plan.Spread);
            w.Write(plan.AdCost);
            w.Write(plan.EventCost);
            w.Write(plan.Trimmed);
            w.Write(plan.EventFallback);
            WritePlan(w, plan.Forecast);
            foreach (var v in plan.Arrivals) w.Write((byte)v.Source);
        }

        private CampaignRecord ReadCampaign(BinaryReader r, ArrivalPlan natural, OpeningConditions morning)
        {
            long start = r.BaseStream.Position;
            Require(r.ReadByte() == 1);
            CampaignRecord record = null;
            if (r.ReadBoolean())
            {
                int seats = r.ReadByte();
                var buy = (Equipment)r.ReadByte();
                var hires = eligible.Where(_ => r.ReadBoolean()).ToArray();
                Require(hires.All(id => !HiredOn.ContainsKey(id)));
                record = Calculate(natural, morning, seats, buy, hires,
                    (CampaignAd)r.ReadByte(), r.ReadBoolean(), r.ReadBoolean());
                Require(record.Plan.Issue == CampaignIssue.None);
            }
            r.BaseStream.Position = start;
            Verify(r, w => WriteCampaign(w, record));
            return record;
        }

        private readonly Func<ICustomerDay> customerFactory;
        public bool UsesCustomers => RuleVersion == CustomerRule || UsesCampaigns;
        public ICustomerDay Customers => book.Customers;
        internal IEnumerable<string> CustomerIds => roster;
        internal string PreferredOn(int day, string guest) => day == Customers.Day
            ? Customers.Preferred(guest) : mornings[day - 1].Preferred(guest);
        public bool UsesTraining => RuleVersion == TrainingRule || UsesCustomers;
        public bool UsesPolicies => RuleVersion == PolicyRule || UsesTraining;
        private Dictionary<string, TrainingPolicy> trainingDraft = new Dictionary<string, TrainingPolicy>(StringComparer.Ordinal);
        public StaffGrowth TrainingOf(string id) => book.TrainingOf(id);
        public TrainingPolicy PlannedTraining(string id) =>
            trainingDraft.TryGetValue(id, out var policy) ? policy : TrainingOf(id).Policy;
        public ServicePolicy Policy { get; private set; }
        public Equipment Owned => book.Owned;
        public int MorningRecovery => book.MorningRecovery;
        public WorkSchedule Draft { get; private set; }
        public Equipment DraftPurchases { get; private set; }
        public bool DraftPurchase => (DraftPurchases & Equipment.WaitingArea) != 0;
        public bool DraftDeferred { get; private set; }
        public int DraftSeats { get; private set; }
        private long draftWrites;
        public bool NeedsRecovery => UsesStaffing && Phase == BusinessPhase.Preparing &&
            History.Count != 0 && History[History.Count - 1].NextFatigue.Values.All(x => x == EmployeeShift.Limit);
        public IEnumerable<int> RecoveryDays => History.Where(d => d.RecoveredBeforeOpening).Select(d => d.Day);
        public IReadOnlyDictionary<string, int> HiredOn => book.HiredOn;
        public IEnumerable<string> Candidates => book.Candidates;
        public DailyCosts Quote(WorkSchedule schedule, bool buy = false) => Quote(schedule, Waiting(buy));
        public DailyCosts Quote(WorkSchedule schedule, Equipment buy) =>
            new DailyCosts(book.Quote(schedule, buy), CurrentCampaign?.Charge ?? default);
        public bool CanDefer(WorkSchedule schedule) => (CurrentCampaign?.Total ?? 0) == 0 && book.CanDefer(schedule);
        private readonly string[] roster;
        private uint arrivalSeed;
        private ArrivalBlock block;
        private readonly List<ArrivalPlan> plans = new List<ArrivalPlan>();
        public IReadOnlyList<ArrivalPlan> Plans => plans.AsReadOnly();
        public ArrivalPlan CurrentPlan => plans.Count == 0 ? null : plans[plans.Count - 1];
        public int RuleVersion { get; private set; }
        public bool UsesProgression => RuleVersion != 0;
        public OpeningConditions Opening => UsesProgression ? mornings[mornings.Count - 1] : null;
        private readonly OpeningConditions.Progress progress = new OpeningConditions.Progress();
        private OpeningConditions NextMorning() => progress.Next(History, book.Customers);

        // Cache the wire representation of immutable posted days, never the current transaction.
        private readonly MemoryStream postedDays = new MemoryStream();
        private int encodedDays;
        private void WriteHistory(BinaryWriter writer)
        {
            if (encodedDays < History.Count)
            {
                using var buffer = new BinaryWriter(postedDays, System.Text.Encoding.UTF8, true);
                while (encodedDays < History.Count)
                {
                    long start = postedDays.Position;
                    try
                    {
                        WriteDay(buffer, encodedDays + 1, History[encodedDays].Seats, journals[encodedDays], History[encodedDays]);
                        encodedDays++;
                    }
                    catch
                    {
                        postedDays.SetLength(start);
                        throw;
                    }
                }
            }
            writer.Write(postedDays.GetBuffer(), 0, (int)postedDays.Length);
        }
        public Guid Id { get; }
        public long Generation { get; private set; }
        public BusinessPhase Phase { get; private set; }
        public ManualFloor Floor { get; private set; }
        public long Balance => book.Balance;
        public int? PurchaseDay { get; private set; }
        public DailyCosts Quote(bool buy) => UsesStaffing && Draft != null ? Quote(Draft, buy) : book.Quote(buy);
        public DailyCosts CurrentCosts => Floor != null ? book.CurrentCosts :
            UsesEquipment && Draft != null ? Quote(Draft, DraftPurchases) : Quote(false);
        public IReadOnlyList<DailyResult> History => book.History;
        public string Notice => file.Notice;
        public bool ReloadRequired => file.Uncertain || Floor?.ReloadRequired == true;
        internal string PathName => file.PathName;

        // Pass StudioStorage.DataDirectory and StudioStorage.ResolveDataFile at the host boundary.
        internal BusinessSave(string directory, Func<string, string> resolve, string fingerprint,
            Guid id, Func<uint, int, int, ManualFloor> factory, bool create,
            IEnumerable<string> arrivalRoster = null, uint? newArrivalSeed = null,
            IEnumerable<string> initialEmployees = null, bool newEquipment = false, bool newPolicies = false,
            bool newTraining = false, IReadOnlyDictionary<string, StaffTalent> talents = null,
            Func<ICustomerDay> customerFactory = null, bool newCampaigns = false, bool newGoals = false, bool newPersonality = false,
            PersonalityRoster personalityRoster = null)
        {
            if (id == Guid.Empty) throw new ArgumentException(nameof(id));
            if (create && customerFactory != null && !newTraining) throw new ArgumentException(nameof(customerFactory));
            if (newCampaigns && (!create || customerFactory == null)) throw new ArgumentException(nameof(newCampaigns));
            profiles = personalityRoster;
            if (newPersonality && profiles == null) throw new InvalidDataException(PersonalityRoster.Mismatch);
            if (newPersonality && !newGoals) throw new ArgumentException(nameof(newPersonality));
            if (newGoals && !newCampaigns) throw new ArgumentException(nameof(newGoals));
            this.customerFactory = customerFactory;
            Id = id;
            roster = arrivalRoster?.ToArray();
            if (newArrivalSeed.HasValue && (!create || roster == null))
                throw new ArgumentException(nameof(newArrivalSeed));
            if (newTraining && !newPolicies || talents != null && !newTraining) throw new ArgumentException(nameof(newTraining));
            if (newPolicies && !newEquipment) throw new ArgumentException(nameof(newPolicies));
            if (newEquipment && initialEmployees == null) throw new ArgumentException(nameof(newEquipment));
            if (initialEmployees != null && !newArrivalSeed.HasValue)
                throw new ArgumentException(nameof(initialEmployees));
            this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
            file = new FloorStorage(resolve(Path.Combine(directory, "Businesses")), fingerprint, id);
            if (resolve(file.PathName) != file.PathName || resolve(file.Mirror) != file.Mirror ||
                resolve(file.PathName + ".lock") != file.PathName + ".lock")
                throw new InvalidDataException("経営保存先が一致しません。");
            var bytes = file.Load();
            if (create)
            {
                if (bytes != null) throw new IOException("既存の経営を上書きできません。");
                // Staffing is opt-in. Older callers keep their original rules.
                RuleVersion = newArrivalSeed.HasValue ? PlannedRule : OpeningConditions.RuleVersion;
                arrivalSeed = newArrivalSeed.GetValueOrDefault();
                if (initialEmployees != null)
                {
                    RuleVersion = newPersonality ? PersonalityRule : newGoals ? GoalRule : newCampaigns ? CampaignRule : customerFactory != null ? CustomerRule : newTraining ? TrainingRule : newPolicies ? PolicyRule : newEquipment ? EquipmentRule : StaffingRule;
                    eligible = factory(2, 4, 2).PlayableEmployees();
                    if (UsesPersonality) foreach (string employee in eligible) profiles.For(employee);
                    starters = initialEmployees.OrderBy(id => id, StringComparer.Ordinal).ToArray();
                    book = new DailyLedger(eligible, starters, equipmentEnabled: UsesEquipment,
                        trainingEnabled: UsesTraining, talents: talents, customers: InitialCustomers());
                    InitializeGoalModule();
                }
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

        private ManualFloor NewFloor(int seats, bool buy, WorkSchedule schedule = null, bool defer = false) =>
            NewFloor(seats, Waiting(buy), schedule, defer);

        private ManualFloor NewFloor(int seats, Equipment buy, WorkSchedule schedule, bool defer)
        {
            Require(seats >= 2 && seats <= 4);
            Require(UsesStaffing == (schedule != null));
            Require(UsesEquipment || (buy & ~Equipment.WaitingArea) == 0);
            var costs = UsesStaffing ? Quote(schedule, buy) : Quote(buy == Equipment.WaitingArea);
            Require(defer ? UsesStaffing && buy == Equipment.None && CanDefer(schedule) : costs.Shortfall(Balance) == 0);
            var floor = factory(book.NextSeed, seats, costs.Capacity);
            Require(floor.WaitingCapacity == costs.Capacity && floor.WaitingPatience == 4);
            Require(floor.SeatCount == seats && floor.DaySeed == book.NextSeed && floor.Revision == 0 &&
                !floor.Finished && !floor.ReloadRequired);
            if (RuleVersion >= PlannedRule)
            {
                Require(CurrentPlan.Day == book.NextDay);
                floor = floor.WithPlan(CurrentPlan, roster, schedule?.Shifts.Keys, Policy);
            }
            floor.UsesPersonality = UsesPersonality;
            floor.BusinessJournal = true;
            if (UsesPersonality) floor.Profiles = profiles;
            if (UsesProgression) floor.SetOpening(Opening, RuleVersion);
            if (UsesStaffing) floor.SetSchedule(schedule);
            if (CurrentCampaign != null && CurrentCampaign.Total > 0)
                floor.SetCampaign(CurrentCampaign.Charge, CurrentCampaign.Arrivals.Select(v => v.Source));
            return floor;
        }

        public void Open(long generation, int seats, bool buy = false, WorkSchedule schedule = null, bool defer = false) =>
            Open(generation, seats, Waiting(buy), schedule, defer);

        public void Open(long generation, int seats, Equipment buy, WorkSchedule schedule, bool defer = false)
        {
            Check(generation);
            Require(Phase == BusinessPhase.Preparing);
            if ((buy & Equipment.WaitingArea) != 0 && (PurchaseDay.HasValue || !UsesStaffing && Quote(true).Shortfall(Balance) != 0))
                throw new InvalidOperationException("購入済み、または待合の購入資金が不足しています。");
            var floor = NewFloor(seats, buy, schedule, defer);
            var choices = UsesTraining ? schedule.Shifts.Keys.ToDictionary(id => id, PlannedTraining, StringComparer.Ordinal) : null;
            if (!UsesTraining) floor.Attach(new Journal(this, floor, null));
            Save(BusinessPhase.Serving, seats, buy: buy, openingSchedule: schedule, defer: defer);
            book.Open(floor, buy, defer, choices);
            if (UsesTraining) floor.Attach(new Journal(this, floor, null));
            Floor = floor;
        }

        // Drafts can be unaffordable. Only Open commits the roster and checks funding.
        public void SaveDraft(long generation, int seats, WorkSchedule schedule, bool buy = false, bool defer = false,
            ServicePolicy? policy = null) =>
            SaveDraft(generation, seats, schedule, Waiting(buy), defer, policy);

        public void SaveTraining(long generation, string id, TrainingPolicy policy)
        {
            Check(generation);
            Require(UsesTraining && Phase == BusinessPhase.Preparing && policy <= TrainingPolicy.Stamina &&
                (HiredOn.ContainsKey(id) || Draft?.Shifts.ContainsKey(id) == true));
            var changes = new Dictionary<string, TrainingPolicy>(trainingDraft, StringComparer.Ordinal) { [id] = policy };
            Save(BusinessPhase.Preparing, DraftSeats, draft: Draft, draftBuy: DraftPurchases,
                defer: DraftDeferred, training: changes);
        }

        public void SavePolicy(long generation, ServicePolicy policy)
        {
            Check(generation);
            Require(UsesPolicies && Phase == BusinessPhase.Preparing);
            Save(BusinessPhase.Preparing, DraftSeats, draft: Draft, draftBuy: DraftPurchases,
                defer: DraftDeferred, selection: policy);
        }

        public void SaveDraft(long generation, int seats, WorkSchedule schedule, Equipment buy, bool defer = false,
            ServicePolicy? policy = null, string trainingId = null, TrainingPolicy? trainingPolicy = null)
        {
            Check(generation);
            Require(UsesStaffing && Phase == BusinessPhase.Preparing && seats >= 2 && seats <= 4);
            Quote(schedule, buy);
            Require(!defer || (buy == Equipment.None && CanDefer(schedule)));
            // Commit the visible roster and individual training choice together, including pending hires.
            Dictionary<string, TrainingPolicy> changes = null;
            if (trainingId != null || trainingPolicy.HasValue)
            {
                Require(UsesTraining && trainingId != null && schedule.Shifts.ContainsKey(trainingId) &&
                    trainingPolicy.HasValue && trainingPolicy.Value <= TrainingPolicy.Stamina);
                changes = new Dictionary<string, TrainingPolicy>(trainingDraft, StringComparer.Ordinal)
                    { [trainingId] = trainingPolicy.Value };
            }
            Save(BusinessPhase.Preparing, seats, draft: schedule, draftBuy: buy, defer: defer,
                selection: policy, training: changes);
        }

        public void OpenDraft(long generation)
        {
            Require(Draft != null);
            Open(generation, DraftSeats, DraftPurchases, Draft, DraftDeferred);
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

        private sealed class Journal : ICustomerJournal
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
            public bool UsesTraining => owner.UsesTraining;
            public ICustomerSeating Seating => owner.Customers;
            public ServicePolicy Policy => owner.UsesPolicies ? owner.Policy : ServicePolicy.Standard;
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
                if (UsesCampaigns) w.Write((byte)v.Source);
                w.Write((byte)v.Status);
                w.Write(v.Employee ?? "");
                w.Write(v.Paid ?? -1);
                w.Write(v.Satisfaction ?? -1);
                if (UsesStaffing)
                {
                    w.Write(v.RawSatisfaction ?? -1);
                    w.Write(v.ExtensionSteps);
                }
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

        private ICustomerDay InitialCustomers()
        {
            if (!UsesCustomers) return null;
            var customers = customerFactory?.Invoke();
            Require(customers != null && customers.Day == 1);
            return customers;
        }

        private void WriteRoster(BinaryWriter w)
        {
            if (UsesPersonality)
            {
                w.Write(ProfileMarker);
                profiles.Write(w);
            }
            w.Write(book.HirePrice);
            w.Write(eligible.Length);
            foreach (var id in eligible) w.Write(id);
            foreach (var id in eligible) w.Write(starters.Contains(id));
            if (UsesTraining)
            {
                w.Write((byte)1); // Growth rules, including initial level and XP scale.
                foreach (var id in eligible) w.Write((byte)TrainingOf(id).Talent);
                if (UsesCustomers) Customers.WriteDefinition(w, eligible, roster);
            }
        }

        private void ReadRoster(BinaryReader r)
        {
            eligible = factory(2, 4, 2).PlayableEmployees();
            if (UsesPersonality)
            {
                if (profiles == null) throw new InvalidDataException(PersonalityRoster.Mismatch);
                if (r.ReadInt32() == ProfileMarker) profiles.Verify(r);
                else r.BaseStream.Position -= sizeof(int); // 19-E: verify original roster and full replay.
                foreach (string id in eligible) profiles.For(id);
            }
            Require(r.ReadInt64() == DailyLedger.DefaultHirePrice && r.ReadInt32() == eligible.Length);
            foreach (var id in eligible) Verify(r, w => w.Write(id));
            var selected = new List<string>();
            foreach (var id in eligible)
            {
                byte flag = r.ReadByte();
                Require(flag <= 1);
                if (flag == 1) selected.Add(id);
            }
            starters = selected.ToArray();
            Dictionary<string, StaffTalent> talents = null;
            if (UsesTraining)
            {
                Require(r.ReadByte() == 1);
                talents = eligible.ToDictionary(id => id, id => (StaffTalent)r.ReadByte(), StringComparer.Ordinal);
            }
            var customers = InitialCustomers();
            if (UsesCustomers) Verify(r, w => customers.WriteDefinition(w, eligible, roster));
            book = new DailyLedger(eligible, starters, equipmentEnabled: UsesEquipment,
                trainingEnabled: UsesTraining, talents: talents, customers: customers);
        }

        // The package fixes the order and length. 255 denotes a candidate not yet hired.
        private void WriteStaff(BinaryWriter w, WorkSchedule schedule, bool defer,
            IReadOnlyDictionary<string, int> hired, int day, DailyCosts costs)
        {
            w.Write(defer);
            foreach (var id in eligible)
            {
                if (!schedule.Shifts.TryGetValue(id, out var shift))
                {
                    w.Write(byte.MaxValue);
                    continue;
                }
                w.Write((byte)shift.Kind);
                w.Write((byte)shift.Fatigue);
                w.Write(hired.TryGetValue(id, out int since) ? since : day);
            }
            if (UsesEquipment) w.Write((byte)costs.Owned);
            w.Write(costs.Purchase);
            w.Write(costs.Maintenance);
            w.Write(costs.Retainers);
            w.Write(costs.Wages);
            w.Write(costs.Hiring);
            w.Write(costs.Total);
        }

        private WorkSchedule ReadStaff(BinaryReader r, Equipment buy, out bool defer)
        {
            long start = r.BaseStream.Position;
            bool deferred = r.ReadBoolean();
            var entries = new Dictionary<string, EmployeeShift>(StringComparer.Ordinal);
            foreach (var id in eligible)
            {
                byte kind = r.ReadByte();
                if (kind == byte.MaxValue) continue;
                entries.Add(id, new EmployeeShift((ShiftKind)kind, r.ReadByte()));
                r.ReadInt32(); // Hire day is checked against the reconstructed roster below.
            }
            var schedule = new WorkSchedule(entries);
            var costs = Quote(schedule, buy);
            r.BaseStream.Position = start;
            Verify(r, w => WriteStaff(w, schedule, deferred, HiredOn, book.NextDay, costs));
            defer = deferred;
            return schedule;
        }

        private void WriteFatigue(BinaryWriter w, DailyResult result)
        {
            w.Write(result.RecoveredBeforeOpening);
            foreach (var id in eligible)
                if (result.NextFatigue.TryGetValue(id, out int fatigue)) w.Write((byte)fatigue);
        }

        private static TrainingPolicy ReadTraining(BinaryReader r)
        {
            var policy = (TrainingPolicy)r.ReadByte();
            Require(policy <= TrainingPolicy.Stamina);
            return policy;
        }

        private void WriteGrowth(BinaryWriter w, DailyResult result)
        {
            w.Write(result.ExtraActions);
            foreach (var id in eligible)
            {
                if (!result.NextTraining.TryGetValue(id, out var state)) continue;
                w.Write((ushort)state.SpeedCredit);
                foreach (var skill in new[] { state.Service, state.Speed, state.Stamina })
                {
                    w.Write((byte)skill.Level);
                    w.Write(skill.Points);
                }
            }
        }

        private void WriteDay(BinaryWriter w, int day, int seats, byte[] bytes, DailyResult result,
            WorkSchedule openingSchedule = null, bool defer = false, Equipment buy = Equipment.None)
        {
            w.Write(day);
            var costs = result?.Costs ?? (openingSchedule == null ? book.CurrentCosts : Quote(openingSchedule, buy));
            // Record effective seats even on the initial write, before book.Open applies the purchase.
            if (UsesEquipment)
            {
                if (costs.Has(Equipment.FifthSeat)) seats = 5;
                w.Write((byte)costs.Purchased);
            }
            if (UsesPolicies) w.Write((byte)(result?.Policy ?? Policy));
            w.Write(seats);
            if (UsesProgression) mornings[day - 1].Write(w);
            if (RuleVersion >= PlannedRule) WritePlan(w, UsesCampaigns
                ? campaigns[day - 1]?.Plan.Natural ?? plans[day - 1] : plans[day - 1]);
            if (UsesCampaigns) WriteCampaign(w, campaigns[day - 1]);
            if (UsesStaffing)
            {
                var schedule = result?.Schedule ?? openingSchedule ?? Floor.Schedule;
                WriteStaff(w, schedule, result?.Deferred ?? (openingSchedule != null ? defer : book.Deferred),
                    result?.HiredOn ?? HiredOn, day, costs);
                if (UsesTraining)
                    foreach (var id in eligible)
                        if (schedule.Shifts.ContainsKey(id))
                            w.Write((byte)(result == null ? PlannedTraining(id) : result.NextTraining[id].Policy));
            }
            w.Write(bytes?.Length ?? 0);
            if (bytes != null) w.Write(bytes);
            if (result == null) return;
            w.Write(result.Opening);
            w.Write(result.Sales);
            w.Write(result.Expenses);
            w.Write(result.Closing);
            if (UsesStaffing) WriteFatigue(w, result);
            if (UsesTraining) WriteGrowth(w, result);
            if (UsesProgression) WriteVisits(w, result);
        }

        private void Save(BusinessPhase phase, int seats = 0, byte[] bytes = null, DailyResult result = null, Equipment buy = Equipment.None,
            WorkSchedule openingSchedule = null, bool defer = false,
            WorkSchedule draft = null, Equipment draftBuy = Equipment.None, ServicePolicy? selection = null,
            Dictionary<string, TrainingPolicy> training = null, CampaignRecord campaign = null)
        {
            if (selection.HasValue)
                Require(UsesPolicies && phase == BusinessPhase.Preparing && Enum.IsDefined(typeof(ServicePolicy), selection.Value));
            // A policy-only edit is a draft write even when no staffing draft exists.
            bool editing = draft != null || selection.HasValue || training != null;
            if (UsesTraining && editing)
            {
                training = (training ?? trainingDraft)
                    .Where(p => HiredOn.ContainsKey(p.Key) || draft?.Shifts.ContainsKey(p.Key) == true)
                    .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            }
            using var stream = new MemoryStream((int)postedDays.Length + 16384);
            using var w = new BinaryWriter(stream);
            int? purchased = (buy & Equipment.WaitingArea) != 0 ? book.NextDay : PurchaseDay;
            var next = UsesProgression && phase == BusinessPhase.Preparing ?
                (editing ? Opening : NextMorning()) : null;
            var nextBlock = RuleVersion >= PlannedRule && next != null && !editing ? BlockFor(next.Day) : block;
            var pendingCampaign = editing ? campaign ?? CurrentRecord : null;
            var pending = editing ? pendingCampaign?.Plan.Natural ?? CurrentPlan : nextBlock != null && next != null ? nextBlock.Plan(next, roster, History) : null;
            w.Write(RuleVersion >= PlannedRule ? RuleVersion : UsesProgression ? 3 : purchased.HasValue ? 2 : 1);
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
                if (RuleVersion >= PlannedRule)
                {
                    w.Write(arrivalSeed);
                    WriteBlock(w, nextBlock);
                    if (UsesStaffing)
                    {
                        WriteRoster(w);
                        w.Write(checked(draftWrites + (editing ? 1 : 0)));
                        if (UsesGoals) WriteGoalActions(w);
                    }
                }
            }
            else if (purchased.HasValue) w.Write(purchased.Value);
            WriteHistory(w);
            if (phase != BusinessPhase.Preparing)
                WriteDay(w, book.NextDay, seats, bytes, result, openingSchedule, defer, buy);
            next?.Write(w);
            if (pending != null) WritePlan(w, pending);
            if (UsesCampaigns && pending != null) WriteCampaign(w, pendingCampaign);
            if (UsesStaffing && phase == BusinessPhase.Preparing)
            {
                if (UsesPolicies) w.Write((byte)(selection ?? Policy));
                w.Write(draft == null ? 0 : seats);
                if (draft != null)
                {
                    w.Write((byte)draftBuy);
                    WriteStaff(w, draft, defer, HiredOn, book.NextDay,
                        new DailyCosts(book.Quote(draft, draftBuy), pendingCampaign?.Plan.Charge ?? default));
                }
                if (UsesTraining)
                    foreach (var id in eligible)
                        w.Write(training != null && training.TryGetValue(id, out var value) ? (byte)value : byte.MaxValue);
            }
            file.Write(stream.ToArray());
            if (UsesTraining)
            {
                if (editing) trainingDraft = training;
                else trainingDraft.Clear();
            }
            Draft = draft;
            DraftPurchases = draftBuy;
            DraftDeferred = draft != null && defer;
            DraftSeats = draft == null ? 0 : seats;
            if (editing)
            {
                if (campaign != null)
                {
                    campaigns[campaigns.Count - 1] = campaign;
                    plans[plans.Count - 1] = campaign.Plan.Forecast;
                }
                Policy = selection ?? Policy;
                draftWrites++;
                Generation++;
                return;
            }
            if (pending != null)
            {
                block = nextBlock;
                plans.Add(pending);
                if (UsesCampaigns) campaigns.Add(null);
            }
            if (next != null) AddMorning(next);
            PurchaseDay = purchased;
            Generation++;
            Phase = phase;
        }

        private void RestoreMorning(BinaryReader r)
        {
            var morning = NextMorning();
            Verify(r, morning.Write);
            if (RuleVersion >= PlannedRule)
            {
                block = BlockFor(morning.Day);
                var plan = block.Plan(morning, roster, History);
                Verify(r, w => WritePlan(w, plan));
                if (UsesCampaigns)
                {
                    var record = ReadCampaign(r, plan, morning);
                    campaigns.Add(record);
                    plan = record?.Plan.Forecast ?? plan;
                }
                plans.Add(plan);
            }
            AddMorning(morning);
        }

        private void AddMorning(OpeningConditions morning)
        {
            if (UsesCustomers && mornings.Count != 0)
                mornings[mornings.Count - 1] = Opening.Archive();
            mornings.Add(morning);
        }

        private static ServicePolicy ReadPolicy(BinaryReader r)
        {
            var policy = (ServicePolicy)r.ReadByte();
            Require(Enum.IsDefined(typeof(ServicePolicy), policy));
            return policy;
        }

        private void Restore(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            int version = r.ReadInt32();
            Require(version >= 1 && version <= PersonalityRule);
            if (r.ReadString() != file.Fingerprint)
                throw new InvalidDataException("営業開始時と素材が異なります。元の素材を選択してください。");
            Require(new Guid(r.ReadBytes(16)) == Id);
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
                    (version >= PlannedRule ? RuleVersion == version && roster != null :
                        RuleVersion >= OpeningConditions.RecordsOnly && RuleVersion <= OpeningConditions.RuleVersion) &&
                    r.ReadInt32() == OpeningConditions.StartDay);
                if (version >= PlannedRule)
                {
                    arrivalSeed = r.ReadUInt32();
                    savedBlock = r.ReadBytes(sizeof(int) + 10);
                    if (UsesStaffing)
                    {
                        ReadRoster(r);
                        draftWrites = r.ReadInt64();
                        Require(draftWrites >= 0 && draftWrites < Generation);
                        expected = checked(expected + draftWrites);
                        InitializeGoalModule();
                        if (UsesGoals) ReadGoalActions(r, Phase == BusinessPhase.Preparing ? checked(days + 1) : days);
                    }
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
                if (UsesGoals) ReplayGoalMorning();
                Require(r.ReadInt32() == book.NextDay);
                var waiting = Waiting(PurchaseDay == book.NextDay);
                var buy = UsesEquipment ? (Equipment)r.ReadByte() : waiting;
                Require((buy & Equipment.WaitingArea) == waiting);
                if (UsesPolicies) Policy = ReadPolicy(r);
                int seats = r.ReadInt32();
                if (UsesProgression) RestoreMorning(r);
                bool defer = false;
                var schedule = UsesStaffing ? ReadStaff(r, buy, out defer) : null;
                Dictionary<string, TrainingPolicy> choices = null;
                if (UsesTraining)
                    choices = eligible.Where(schedule.Shifts.ContainsKey)
                        .ToDictionary(id => id, id => ReadTraining(r), StringComparer.Ordinal);
                // Never construct a five-seat floor from an unverified seat count.
                var floor = NewFloor(UsesEquipment && seats == 5 ? 4 : seats, buy, schedule, defer);
                int length = r.ReadInt32();
                Require(length >= 0 && length <= bytes.Length - r.BaseStream.Position);
                var payload = length == 0 ? null : r.ReadBytes(length);
                uint seed = book.NextSeed;
                book.Open(floor, buy, defer, choices);
                Require(floor.SeatCount == seats);
                floor.Attach(new Journal(this, floor, payload));
                Require(floor.DaySeed == seed);
                expected += 1L + floor.Generation;
                if (i < count)
                {
                    Require(floor.Finished);
                    var result = book.Close(floor);
                    Require(result.Opening == r.ReadInt64() && result.Sales == r.ReadInt64() &&
                        result.Expenses == r.ReadInt64() && result.Closing == r.ReadInt64());
                    if (UsesStaffing) Verify(r, w => WriteFatigue(w, result));
                    if (UsesTraining) Verify(r, w => WriteGrowth(w, result));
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
            if (UsesGoals && Phase == BusinessPhase.Preparing) ReplayGoalMorning();
            if (UsesProgression && Phase == BusinessPhase.Preparing) RestoreMorning(r);
            if (UsesStaffing && Phase == BusinessPhase.Preparing)
            {
                if (UsesPolicies) Policy = ReadPolicy(r);
                DraftSeats = r.ReadInt32();
                Require(CurrentCampaign == null || DraftSeats != 0);
                if (DraftSeats != 0)
                {
                    Require(draftWrites > 0 && DraftSeats >= 2 && DraftSeats <= 4);
                    byte purchase = r.ReadByte();
                    Require(UsesEquipment || purchase <= 1);
                    DraftPurchases = (Equipment)purchase;
                    Draft = ReadStaff(r, DraftPurchases, out bool deferred);
                    DraftDeferred = deferred;
                    Require(!deferred || (DraftPurchases == Equipment.None && CanDefer(Draft)));
                }
                if (UsesTraining)
                    foreach (var id in eligible)
                    {
                        byte value = r.ReadByte();
                        if (value == byte.MaxValue) continue;
                        Require(draftWrites > 0 && value <= (byte)TrainingPolicy.Stamina &&
                            (HiredOn.ContainsKey(id) || Draft?.Shifts.ContainsKey(id) == true));
                        trainingDraft.Add(id, (TrainingPolicy)value);
                    }
            }
            if (savedBlock != null)
            {
                using var blockReader = new BinaryReader(new MemoryStream(savedBlock));
                Verify(blockReader, w => WriteBlock(w, block));
            }
            Require(expected == Generation && balance == Balance && r.BaseStream.Position == bytes.Length);
        }
    }
}
