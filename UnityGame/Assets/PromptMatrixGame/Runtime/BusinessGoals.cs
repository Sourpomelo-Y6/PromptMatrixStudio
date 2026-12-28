using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal enum GoalKind : byte { Volume, Comfort, Profit, Black, Team, Growth, Regular, Quality, Request }
    internal enum GoalStatus : byte { Active, Achieved, Missed, Insufficient, Abandoned }
    internal enum Badge : byte { Open, Year, Thousand, Discover, Loyal, Favorite, Mentor, Flyer, Seasons, Steady, Small, Large }

    // A settled day's contributions. No references to the live floor or its ledger.
    internal sealed partial class GoalDay
    {
        public int Day { get; }
        public int Seats { get; }
        public long Net { get; }
        public int Visits { get; }
        public int Completed { get; }
        public int Satisfaction { get; }
        public int Wait { get; }
        public int Regular { get; }
        public int Requests => Preferred.Count;
        public int Met => Served.Count;
        public int Ads { get; }
        public bool Team { get; }
        public bool NewRegular { get; }
        public CampaignSeason? Festival { get; }
        public IReadOnlyList<string> Guests { get; }
        public IReadOnlyList<string> Preferred { get; }
        public IReadOnlyList<string> Served { get; }
        public IReadOnlyList<string> Grown { get; }

        public GoalDay(DailyResult result, DailyResult previous, CustomerMorning next)
        {
            if (result == null || next == null || next.Day != result.Day + 1 ||
                (previous?.Day ?? 0) != result.Day - 1 || !result.RegularsEnabled ||
                result.NextTraining == null || (previous != null && previous.NextTraining == null))
                throw new ArgumentException("Expected consecutive settlements and the following morning.");
            Day = result.Day;
            Seats = result.Seats;
            Net = result.Net;
            Visits = result.Visits.Count;
            Guests = Array.AsReadOnly(result.Visits.Select(v => v.Guest).Distinct().ToArray());
            if (result.Costs.Campaign.EventCost > 0) Festival = new CampaignCalendar(Day).Season;
            var team = new HashSet<string>();
            var preferred = new List<string>();
            var served = new List<string>();
            foreach (var v in result.Visits)
            {
                if (v.Status != VisitStatus.Completed) continue;
                Completed++;
                Satisfaction += v.Satisfaction.Value;
                Wait += v.SeatedAt.Value - v.Arrival;
                team.Add(v.Employee);
                int? since = next.RegularSince(v.Guest);
                if (since < Day) Regular++;
                if (since == Day) NewRegular = true;
                if (v.Source == ArrivalSource.Advertisement) Ads++;
                if (v.PreferredEmployee == null) continue;
                preferred.Add(v.PreferredEmployee);
                if (v.Employee == v.PreferredEmployee) served.Add(v.Employee);
            }
            Team = team.Count >= 2;
            Preferred = preferred.AsReadOnly();
            Served = served.AsReadOnly();
            var grown = new List<string>();
            foreach (var pair in result.NextTraining)
            {
                StaffGrowth before = null;
                previous?.NextTraining.TryGetValue(pair.Key, out before);
                if (Improved(before, pair.Value)) grown.Add(pair.Key);
            }
            Grown = grown.AsReadOnly();
        }

        internal static bool Improved(StaffGrowth before, StaffGrowth after) =>
            after.Service.Level > (before?.Service.Level ?? StaffAbility.Initial) ||
            after.Speed.Level > (before?.Speed.Level ?? StaffAbility.Initial) ||
            after.Stamina.Level > (before?.Stamina.Level ?? StaffAbility.Initial);
    }

    internal readonly struct GoalTargets
    {
        public const int Version = 1;
        public readonly int Volume, Comfort, Profit;
        public GoalTargets(int duration, int seats)
        {
            if (seats < 2 || seats > 5) throw new ArgumentOutOfRangeException(nameof(seats));
            Comfort = seats switch { 2 => 52, 3 => 75, 4 => 87, _ => 90 };
            (Volume, Profit) = duration switch
            {
                7 => seats switch { 2 => (28, 9000), 3 => (40, 14000), 4 => (47, 18000), _ => (48, 18500) },
                30 => seats switch { 2 => (120, 39000), 3 => (170, 62000), 4 => (200, 77000), _ => (205, 78500) },
                _ => throw new ArgumentOutOfRangeException(nameof(duration))
            };
        }
    }

    internal readonly struct Reputation
    {
        public readonly int? Quality, Comfort, Support, Popularity;
        internal Reputation(GoalPeriod p)
        {
            Quality = Comfort = Support = Popularity = null;
            if (p.Days == 0) return;
            long c = p.Completed, v = p.Visits, q = p.Requests;
            if (v >= 4 * p.Days)
            {
                int k = new GoalTargets(30, p.MaxSeats).Volume;
                Popularity = Score(2400 * c, k * p.Days);
                if (c >= 3 * p.Days)
                    Comfort = Score(80 * c * c + 5 * Math.Max(0, 4 * c - p.Wait) * v, v * c);
            }
            if (c < 3 * p.Days) return;
            Quality = Score(p.Satisfaction, c);
            if (q >= p.Days) Support = Score(30 * p.Regular * q + 70 * p.Met * c, c * q);
        }

        private static int Score(long numerator, long denominator) =>
            (int)Math.Min(100, Math.Max(0, numerator / denominator));
    }

    internal sealed class GoalPeriod
    {
        public int Days { get; }
        public int MaxSeats { get; }
        public int Visits { get; }
        public int Completed { get; }
        public int Satisfaction { get; }
        public int Wait { get; }
        public int Regular { get; }
        public int Requests { get; }
        public int Met { get; }
        public long Net { get; }
        public int BlackDays { get; }
        public int TeamDays { get; }
        public int Grown { get; }
        public string TopEmployee { get; }
        public int TopRequests { get; }
        public Reputation Scores => new Reputation(this);

        public GoalPeriod(IEnumerable<GoalDay> days)
        {
            var grown = new HashSet<string>();
            var requests = new Dictionary<string, int>();
            int last = 0;
            foreach (var d in days)
            {
                if (Days >= 30 || (Days > 0 && d.Day != last + 1)) throw new ArgumentException(nameof(days));
                last = d.Day;
                Days++;
                MaxSeats = Math.Max(MaxSeats, d.Seats);
                Visits += d.Visits;
                Completed += d.Completed;
                Satisfaction += d.Satisfaction;
                Wait += d.Wait;
                Regular += d.Regular;
                Requests += d.Requests;
                Met += d.Met;
                Net = checked(Net + d.Net);
                if (d.Net > 0) BlackDays++;
                if (d.Team) TeamDays++;
                grown.UnionWith(d.Grown);
                foreach (string id in d.Preferred)
                {
                    requests.TryGetValue(id, out int old);
                    requests[id] = old + 1;
                    if (old + 1 > TopRequests || (old + 1 == TopRequests && string.CompareOrdinal(id, TopEmployee) < 0))
                    {
                        TopEmployee = id;
                        TopRequests = old + 1;
                    }
                }
            }
            Grown = grown.Count;
        }

        // Verdict and analysis share the exact, unrounded target and sample requirements.
        public GoalRequirement Requirement(GoalKind kind, int duration)
        {
            if (Days > duration || (duration != 7 && duration != 30)) throw new ArgumentOutOfRangeException(nameof(duration));
            if (Days == 0) throw new InvalidOperationException("No settled day in this attempt.");
            var target = new GoalTargets(duration, MaxSeats);
            return kind switch
            {
                GoalKind.Volume => new GoalRequirement(Completed, target.Volume),
                GoalKind.Comfort => new GoalRequirement(100L * Completed, target.Comfort, Visits, 4 * duration),
                GoalKind.Profit => new GoalRequirement(Net, target.Profit),
                GoalKind.Black => new GoalRequirement(BlackDays, duration),
                GoalKind.Team => new GoalRequirement(TeamDays, duration == 7 ? 5 : 22),
                GoalKind.Growth => new GoalRequirement(Grown, duration == 7 ? 2 : 3),
                GoalKind.Regular => new GoalRequirement(100L * Regular, 70, Completed, 3 * duration),
                GoalKind.Quality => new GoalRequirement(Satisfaction, 80, Completed, 3 * duration),
                GoalKind.Request => new GoalRequirement(100L * Met, 40, Requests, duration),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
        }

        public GoalStatus Judge(GoalKind kind, int duration)
        {
            if (duration != 7 && duration != 30) throw new ArgumentOutOfRangeException(nameof(duration));
            if (kind > GoalKind.Request) throw new ArgumentOutOfRangeException(nameof(kind));
            if (Days == 0) return GoalStatus.Active;
            var rule = Requirement(kind, duration);
            if (Days < duration && !((kind == GoalKind.Team || kind == GoalKind.Growth) && rule.Met))
                return GoalStatus.Active;
            if (rule.MissingSamples > 0) return GoalStatus.Insufficient;
            return rule.Met ? GoalStatus.Achieved : GoalStatus.Missed;
        }
    }

    internal readonly struct GoalRequirement
    {
        public readonly long Numerator;
        public readonly int Target, Denominator, MinimumSamples;
        public int MissingSamples => Math.Max(0, MinimumSamples - Denominator);
        public bool Met => MissingSamples == 0 && Numerator >= (long)Target * Denominator;
        public double? Actual => Denominator == 0 ? (double?)null : (double)Numerator / Denominator;
        public double? Shortfall => MissingSamples > 0 || Denominator == 0 ? (double?)null : Math.Max(0, Target - Actual.Value);

        internal GoalRequirement(long numerator, int target, int denominator = 1, int minimumSamples = 0)
        {
            Numerator = numerator;
            Target = target;
            Denominator = denominator;
            MinimumSamples = minimumSamples;
        }
    }


    // One instance per business. Feed committed days in order, including during replay.
    internal sealed class GoalHistory
    {
        private readonly int rosterSize;
        private readonly Queue<GoalDay> recent = new Queue<GoalDay>();
        private readonly Dictionary<string, int> first = new Dictionary<string, int>();
        private readonly Dictionary<string, long> served = new Dictionary<string, long>();
        private readonly Dictionary<Badge, int> unlocked = new Dictionary<Badge, int>();
        private readonly HashSet<string> mentors = new HashSet<string>();
        private readonly HashSet<CampaignSeason> seasons = new HashSet<CampaignSeason>();
        private long completed, ads;
        private int black;
        public int Day { get; private set; }
        public IReadOnlyDictionary<Badge, int> Unlocked { get; }
        public GoalPeriod Current => Last(Math.Min(Day, 30));
        public GoalPeriod Previous => Day < 60 ? null : new GoalPeriod(recent.Take(30));

        public GoalHistory(int rosterSize)
        {
            if (rosterSize < 1) throw new ArgumentOutOfRangeException(nameof(rosterSize));
            this.rosterSize = rosterSize;
            Unlocked = new System.Collections.ObjectModel.ReadOnlyDictionary<Badge, int>(unlocked);
        }

        public GoalPeriod Last(int days)
        {
            if (days < 0 || days > 30 || days > Day) throw new ArgumentOutOfRangeException(nameof(days));
            return new GoalPeriod(recent.Skip(recent.Count - days));
        }

        public int NewGuests(bool previous = false)
        {
            if (previous && Day < 60) throw new InvalidOperationException();
            int end = previous ? Day - 30 : Day;
            return recent.Where(d => d.Day <= end && d.Day > end - 30)
                .Sum(d => d.Guests.Count(id => first[id] == d.Day));
        }

        public bool CanStart(GoalKind kind, int duration, IReadOnlyCollection<StaffGrowth> hired)
        {
            if (duration != 7 && duration != 30) throw new ArgumentOutOfRangeException(nameof(duration));
            if (kind > GoalKind.Request) throw new ArgumentOutOfRangeException(nameof(kind));
            return kind switch
            {
                GoalKind.Team => hired.Count >= 2,
                GoalKind.Growth => hired.Count(s => s.Service.Level < StaffAbility.Maximum ||
                    s.Speed.Level < StaffAbility.Maximum || s.Stamina.Level < StaffAbility.Maximum) >= (duration == 7 ? 2 : 3),
                GoalKind.Regular => unlocked.ContainsKey(Badge.Loyal),
                GoalKind.Request => Day >= duration && Last(duration).Requests >= duration,
                _ => true
            };
        }

        public IReadOnlyList<Badge> Append(GoalDay d)
        {
            if (d == null) throw new ArgumentNullException(nameof(d));
            if (d.Day == Day) return Array.Empty<Badge>();
            if (d.Day != Day + 1) throw new InvalidOperationException("Missing or out-of-order settlement.");
            Day = d.Day;
            recent.Enqueue(d);
            if (recent.Count > 60) recent.Dequeue();
            var earned = new List<Badge>();
            void Award(Badge id, bool condition)
            {
                if (!condition || unlocked.ContainsKey(id)) return;
                unlocked.Add(id, Day);
                earned.Add(id);
            }
            completed += d.Completed;
            ads += d.Ads;
            black = d.Net > 0 ? black + 1 : 0;
            foreach (string guest in d.Guests)
                if (!first.ContainsKey(guest)) first.Add(guest, Day);
            mentors.UnionWith(d.Grown);
            if (d.Festival.HasValue) seasons.Add(d.Festival.Value);
            Award(Badge.Open, true);
            Award(Badge.Year, Day >= 365);
            Award(Badge.Thousand, completed >= 1000);
            Award(Badge.Discover, first.Count >= Math.Min(10, rosterSize));
            Award(Badge.Loyal, d.NewRegular);
            foreach (string id in d.Served)
            {
                served.TryGetValue(id, out long prior);
                served[id] = prior + 1;
                Award(Badge.Favorite, prior + 1 >= 100);
            }
            Award(Badge.Mentor, mentors.Count >= 3);
            Award(Badge.Flyer, ads >= 100);
            Award(Badge.Seasons, seasons.Count == 4);
            Award(Badge.Steady, black >= 30);
            if (Day >= 30 && (!unlocked.ContainsKey(Badge.Small) || !unlocked.ContainsKey(Badge.Large)))
            {
                var p = Current;
                Award(Badge.Small, p.MaxSeats <= 3 && p.Completed >= 90 && p.Satisfaction >= 80L * p.Completed);
                Award(Badge.Large, recent.Skip(recent.Count - 30).All(x => x.Seats == 5) &&
                    p.Completed >= 205 && p.Completed * 100L >= 90L * p.Visits);
            }
            return earned.AsReadOnly();
        }
    }
}
