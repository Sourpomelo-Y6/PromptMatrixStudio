using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    [Flags]
    internal enum WaitReason : byte { None = 0, NoSeat = 1, NoStaff = 2, NoInteraction = 4 }

    internal enum ArrivalSource { Natural, Advertisement, Event }

    internal enum VisitStatus { Waiting, Seated, Full, Timeout, Closing, Completed, Cancelled }

    internal sealed class FloorVisit
    {
        public Guid Id { get; internal set; } = Guid.NewGuid();
        public int Number { get; }
        public ArrivalSource Source { get; internal set; }
        public string Guest { get; }
        public int Arrival { get; }
        public VisitStatus Status { get; internal set; }
        public int Seat { get; internal set; }
        public SeatAdvice Advice { get; internal set; }
        public string Employee { get; internal set; }
        public WaitReason WaitReasons { get; internal set; }
        public int ExtensionSteps { get; internal set; }
        public int? SeatedAt { get; internal set; }
        public int QueuePositionAtArrival { get; internal set; }
        public int OpenSeatSteps { get; internal set; }
        public string Reservation { get; internal set; }
        public bool Intervening { get; internal set; }
        public bool Switching { get; internal set; }
        internal NormalPlaySessionV3 Session { get; set; }
        public PlayPhaseV3? Phase => Session?.Phase;
        public NormalPlayStateV2 State => Session?.State;
        public IReadOnlyList<PlayEntryV3> History => Session?.History;
        public NormalPlayScoreV2 Score => Session?.Score;
        public int? Paid => Status == VisitStatus.Completed || Status == VisitStatus.Cancelled
            ? Session.Fee : null;

        internal FloorVisit Copy() => (FloorVisit)MemberwiseClone();

        internal void Publish(FloorVisit next)
        {
            Status = next.Status;
            Seat = next.Seat;
            Advice = next.Advice;
            Employee = next.Employee;
            SeatedAt = next.SeatedAt;
            QueuePositionAtArrival = next.QueuePositionAtArrival;
            OpenSeatSteps = next.OpenSeatSteps;
            WaitReasons = next.WaitReasons;
            ExtensionSteps = next.ExtensionSteps;
            Session = next.Session;
            Reservation = next.Reservation;
            Intervening = next.Intervening;
            Switching = next.Switching;
        }

        internal FloorVisit(int number, string guest, int arrival)
        {
            Number = number;
            Guest = guest;
            Arrival = arrival;
        }
    }

    // One operation at a time on the game thread. Seat numbers are 1-based.
    // Visits remain in arrival order after departure and double as the receipt ledger.
    internal sealed partial class ManualFloor
    {
        private List<FloorVisit> visits = new List<FloorVisit>();
        private readonly HashSet<string> employees;
        private readonly string[] guests;
        private readonly int[] arrivals;
        private ArrivalSource[] arrivalSources = null; // Standalone floor fixtures have only natural arrivals.
        private readonly int capacity;
        private int patience;
        private uint seed;
        private readonly Func<string, string, string, uint, NormalPlaySessionV3> start;
        private bool advancing;

        public IReadOnlyList<FloorVisit> Visits { get; private set; }
        public IEnumerable<FloorVisit> Queue => visits.Where(v => v.Status == VisitStatus.Waiting);
        public IEnumerable<FloorVisit> Occupied => visits.Where(v => v.Status == VisitStatus.Seated).OrderBy(v => v.Seat);
        public int SeatCount { get; private set; }
        public int ClosingTime { get; }
        public int Time { get; private set; }
        public bool Closed => Time == ClosingTime;
        public bool Finished => Closed && !Occupied.Any();
        public long Revision { get; private set; }
        public int Sales => visits.Sum(v => v.Paid ?? 0);
        public int Completed => visits.Count(v => v.Status == VisitStatus.Completed);
        public WorkSchedule Schedule { get; private set; }

        private Dictionary<string, StaffGrowth> training;
        internal StaffGrowth TrainingOf(string employee) => training?[employee];
        internal bool UsesTraining => training != null;
        internal int ExtraActions { get; private set; }

        internal void SetTraining(Dictionary<string, StaffGrowth> opening)
        {
            if (storage != null || Revision != 0 || UsesTraining || Schedule == null ||
                !employees.SetEquals(opening.Keys)) throw new InvalidOperationException();
            training = new Dictionary<string, StaffGrowth>(opening, StringComparer.Ordinal);
        }

        internal void SetSchedule(WorkSchedule schedule)
        {
            if (schedule == null) throw new ArgumentNullException(nameof(schedule));
            if (Revision != 0 || Schedule != null || storage != null || !GrowthEnabled ||
                ClosingTime != EmployeeShift.Closing || interactionOrder.Length == 0 ||
                schedule.RequiresRecovery || !employees.SetEquals(schedule.Shifts.Keys))
                throw new InvalidOperationException("営業条件と勤務表が一致しません。");
            Schedule = schedule;
        }

        internal void CheckCustomerRoster()
        {
            if (CustomerSeating == null) return;
            foreach (var guest in guests.Distinct(StringComparer.Ordinal))
                foreach (var employee in employees)
                    CustomerSeating.Affinity(employee, guest);
        }

        private bool OnDuty(string employee) => Schedule == null ||
            Schedule.Shifts[employee].StatusAt(Time) == ShiftStatus.Available;

        // Without an eligible pairing, waiting must not block the clock or semi-automatic play.
        public bool CanSeat => Mode != ServiceMode.Automatic && HasRoom &&
            (Schedule == null || Queue.Any(v => Recommend(v.Id) != null));
        private bool HasRoom => !Closed && Queue.Any() && Occupied.All(v => v.Phase == PlayPhaseV3.Ready) &&
            Occupied.Count() < Math.Min(SeatCount, employees.Count);
        public string Error { get; private set; }

        public ManualFloor(IEnumerable<string> staff, IEnumerable<string> customers,
            Func<string, string, string, uint, NormalPlaySessionV3> start, uint seed,
            int seats = 2, int close = 20, int capacity = 2, int patience = 4, int[] schedule = null,
            string[] interactions = null, Func<string, string, bool> affinity = null,
            ServicePolicy policy = ServicePolicy.Standard)
        {
            if (!Enum.IsDefined(typeof(ServicePolicy), policy)) throw new ArgumentOutOfRangeException(nameof(policy));
            Policy = policy;
            interactionOrder = interactions?.ToArray() ?? Array.Empty<string>();
            matches = affinity ?? ((employee, guest) => false);
            employees = new HashSet<string>(staff, StringComparer.Ordinal);
            guests = customers.ToArray();
            arrivals = schedule?.ToArray() ?? new[] { 0, 0, 3, 5, 8, 10, 13, 16 };
            if (seats < 1 || seats > 4 || close < 1 || capacity < 1 || patience < 1 ||
                employees.Count == 0 || employees.Any(string.IsNullOrWhiteSpace) ||
                guests.Length == 0 || guests.Any(string.IsNullOrWhiteSpace) ||
                arrivals.Any(t => t < 0 || t >= close) || !arrivals.SequenceEqual(arrivals.OrderBy(t => t)))
                throw new ArgumentException("営業条件が不正です。");
            this.start = start ?? throw new ArgumentNullException(nameof(start));
            this.seed = seed;
            SeatCount = seats;
            ClosingTime = close;
            this.capacity = capacity;
            this.patience = patience;
            Visits = visits.AsReadOnly();
        }

        public int Remaining(FloorVisit visit) => visit.Status == VisitStatus.Waiting
            ? patience - (Time - visit.Arrival) : 0;

        private bool Current(long revision) => !advancing && !ReloadRequired && revision == Revision;
        private FloorVisit Find(Guid id) => visits.FirstOrDefault(v => v.Id == id);
        private bool Changed()
        {
            Error = null;
            Revision++;
            return true;
        }

        public bool Seat(long revision, Guid id, int seat, string employee, string initial)
        {
            var v = Find(id);
            if (!Current(revision) || !CanSeat || v?.Status != VisitStatus.Waiting ||
                seat < 1 || seat > SeatCount || !employees.Contains(employee) || !OnDuty(employee) ||
                (Schedule != null && !interactionOrder.Contains(initial)) || string.IsNullOrWhiteSpace(initial) ||
                Occupied.Any(x => x.Seat == seat || x.Employee == employee)) return false;
            if (storage != null) return Commit(new Command(Operation.Seat, id, seat, employee, initial));
            try
            {
                var advice = Recommend(id, initial);
                Assign(v, seat, employee, initial);
                v.Advice = advice;
                return Changed();
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException ||
                e is ArgumentException || e is KeyNotFoundException || e is UnauthorizedAccessException)
            {
                Error = e.Message;
                return false;
            }
        }

        internal bool UsesPersonality { get; set; }
        internal PersonalityRoster Profiles { get; set; }
        internal bool BusinessJournal { get; set; }

        private NormalPlaySessionV3 StartSession(FloorVisit v, string employee, string initial)
        {
            // Stable per arrival, independent of the order of manual seat selection.
            uint random = unchecked(seed + (uint)(v.Number - 1) * 0x9E3779B9u);
            var play = start(employee, v.Guest, initial, random);
            if (CustomerSeating != null)
            {
                var affinity = CustomerSeating.Affinity(employee, v.Guest);
                play.SetAffinity(affinity.Stars, affinity.Points);
            }
            if (!UsesPersonality) play.SetPersonality(default);
            else
            {
                var profile = Profiles.For(employee);
                if (!profile.Active) return play.SetPersonality(default);
                var past = CustomerSeating as IVisitHistory;
                int prior = past?.PreviousVisits(v.Guest) ?? 0;
                if (prior < 3)
                    prior += visits.Count(x => x.Number < v.Number && x.Guest == v.Guest);
                string requested = Preferred?.Invoke(v.Guest);
                play.SetPersonality(new ServicePersonality(profile.Style, profile.Skill,
                    prior < 3, past?.IsRegular(v.Guest) == true, requested != null && requested != employee));
            }
            return play;
        }

        private void Assign(FloorVisit v, int seat, string employee, string initial)
        {
            v.Session = StartSession(v, employee, initial);
            v.Seat = seat;
            v.SeatedAt = Time;
            v.Employee = employee;
            v.Status = VisitStatus.Seated;
        }

        // null clears a pending choice. No random draw or asset load until Advance.
        public bool Reserve(long revision, Guid id, string choice, bool switching = false)
        {
            var v = Find(id);
            if (!Current(revision) || v?.Phase != PlayPhaseV3.Ready || !Manual(v)) return false;
            if (choice != null && (switching ? v.Session.CheckSwitch(choice) != SwitchBlock.None :
                v.Session.CheckAction(choice) != ActionBlockV2.None)) return false;
            v.Reservation = choice;
            v.Switching = choice != null && switching;
            return Changed();
        }

        public bool Advance(long revision, bool deferSeating = false)
        {
            if (!Current(revision) || !ReadyToAdvance(deferSeating)) return false;
            bool ok;
            if (storage != null) ok = Commit(new Command(Operation.Advance, defer: deferSeating));
            else
            {
                var next = Detached();
                advancing = true;
                try
                {
                    ok = next.Step();
                    if (ok) Publish(next);
                    else Error = next.Error;
                }
                finally { advancing = false; }
            }
            if (!ok || !CanRun) Pause();
            var request = pendingIntervention;
            pendingIntervention = null;
            if (ok && request.HasValue && Find(request.Value)?.Status == VisitStatus.Seated)
                Intervene(Revision, request.Value);
            return ok;
        }

        private bool ReadyToAdvance(bool defer) => !Finished && (!CanSeat || defer) &&
            Occupied.All(v => v.Phase == PlayPhaseV3.Ready && (!Manual(v) || v.Reservation != null));

        // Observe the queue after assignment, before new arrivals. A manual delay is not a shortage.
        private void ObserveWaiting()
        {
            if (Schedule == null || !Queue.Any()) return;
            var busy = new HashSet<string>(Occupied.Select(v => v.Employee), StringComparer.Ordinal);
            var reason = busy.Count >= SeatCount ? WaitReason.NoSeat :
                !employees.Any(id => OnDuty(id) && !busy.Contains(id)) ? WaitReason.NoStaff : WaitReason.None;
            foreach (var visit in Queue)
            {
                if (reason != WaitReason.None) visit.WaitReasons |= reason;
                else if (Recommend(visit.Id) == null) visit.WaitReasons |= WaitReason.NoInteraction;
            }
        }

        // Only invoked on a detached floor. Failed assignments, draws and payments are discarded together.
        private bool ExecuteChoice(FloorVisit visit)
        {
            var play = visit.Session;
            bool ok = visit.Switching
                ? play.TryChoose(play.Cursor) && play.TrySwitch(play.Cursor, visit.Reservation)
                : play.TryPlay(play.Cursor, visit.Reservation) == ActionBlockV2.None;
            if (!ok)
            {
                Error = $"席{visit.Seat}：{play.AssetError ?? "予約を実行できません。"}";
                return false;
            }
            visit.Reservation = null;
            visit.Switching = false;
            return true;
        }

        private bool Step()
        {
            try
            {
                if (!StepAutomatic()) return false;
                ObserveWaiting();
                if (!Closed)
                {
                    while (visits.Count < arrivals.Length && arrivals[visits.Count] == Time)
                    {
                        var arrival = new FloorVisit(visits.Count + 1, guests[visits.Count % guests.Length], Time);
                        if (arrivalSources != null) arrival.Source = arrivalSources[visits.Count];
                        int waiting = Queue.Count();
                        if (waiting >= capacity) arrival.Status = VisitStatus.Full;
                        else arrival.QueuePositionAtArrival = waiting + 1;
                        visits.Add(arrival);
                    }
                }
                foreach (var v in Occupied.ToArray())
                {
                    var play = v.Session;
                    if (!ExecuteChoice(v)) return false;
                    if (!Closed) v.OpenSeatSteps++;
                    if (Schedule != null && Time >= EmployeeShift.Changeover &&
                        Schedule.Shifts[v.Employee].Kind == ShiftKind.Early)
                        v.ExtensionSteps++;
                    if (Manual(v)) continue;
                    if (!play.TryRead(play.Cursor)) throw new InvalidOperationException();
                    if (UsesTraining && play.Phase == PlayPhaseV3.Ready)
                    {
                        training[v.Employee] = training[v.Employee].AccumulateSpeed(out bool extra);
                        if (extra)
                        {
                            // A second action consumes no additional seat or overtime step.
                            if (!ChooseAutomatic(v) || !ExecuteChoice(v)) return false;
                            if (!play.TryRead(play.Cursor)) throw new InvalidOperationException();
                            ExtraActions++;
                        }
                    }
                    if (play.Phase == PlayPhaseV3.Finished) MarkPaid(v);
                }
                if (!Closed)
                {
                    Time++;
                    foreach (var v in Queue)
                    {
                        if (Remaining(v) <= 0) v.Status = VisitStatus.Timeout;
                        else if (Closed) v.Status = VisitStatus.Closing;
                    }
                }
                return Changed();
            }
            catch (Exception e) when (FloorStorage.FileError(e))
            {
                Error = e.Message;
                return false;
            }
        }

        public bool Read(long revision, Guid id)
        {
            if (storage != null) return Current(revision) && Commit(new Command(Operation.Read, id));
            var play = Find(id)?.Session;
            return Current(revision) && play != null && play.TryRead(play.Cursor) && Changed();
        }

        public bool ConfirmEnd(long revision, Guid id)
        {
            var v = Find(id);
            if (!Current(revision) || v?.Phase != PlayPhaseV3.Ready || !Manual(v) || v.Reservation != null) return false;
            if (storage != null) return Commit(new Command(Operation.End, id));
            var play = v.Session;
            return play.TryConfirmEnd(play.Cursor) && play.TryEnd(play.Cursor) && Changed();
        }

        public FloorVisit Settle(long revision, Guid id)
        {
            var v = Find(id);
            if (v?.Paid != null) return v;
            if (!Current(revision) || v?.Phase != PlayPhaseV3.Finished) return null;
            if (storage != null) return Commit(new Command(Operation.Settle, id)) ? v : null;
            MarkPaid(v);
            Changed();
            return v;
        }

        private static void MarkPaid(FloorVisit v)
        {
            v.Intervening = false;
            v.Status = v.State.End == NormalPlayEndV2.Cancelled ? VisitStatus.Cancelled : VisitStatus.Completed;
        }
    }
}
