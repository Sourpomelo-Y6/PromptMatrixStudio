using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class DailyLedger
    {
        public GoalSession Goals { get; private set; }
        internal bool IsGoalMorning => !posting && (current == null || posted != null);

        // Explicit opt-in before day one. Existing save versions never call this.
        public GoalSession EnableGoals()
        {
            if (Goals != null || current != null || history.Count != 0 || !EquipmentEnabled ||
                !UsesTraining || !(Customers is CustomerDay customers))
                throw new InvalidOperationException("新規経営の初日の開店前にのみ設定できます。");
            return Goals = new GoalSession(this, customers.GuestCount);
        }

        partial void OnSettlement(DailyResult result)
        {
            if (Goals == null) return;
            var previous = result.Day == 1 ? null : history[result.Day - 2];
            Goals.Settle(new GoalDay(result, previous, ((CustomerDay)Customers).Morning));
        }
    }

    // Immutable snapshots allow a results screen to keep the previous day's values.
    internal sealed class GoalAttempt
    {
        public long Id { get; }
        public int Version { get; } = GoalTargets.Version;
        public GoalKind Kind { get; }
        public int Duration { get; }
        public int StartDay { get; }
        public int Deadline => checked(StartDay + Duration - 1);
        public int? EndDay { get; }
        public GoalPeriod Progress { get; }
        public GoalStatus Status { get; }
        public int Remaining => Duration - Progress.Days;

        internal GoalAttempt(long id, GoalKind kind, int duration, int startDay, GoalPeriod progress,
            GoalStatus status = GoalStatus.Active, int? endDay = null)
        {
            Id = id;
            Kind = kind;
            Duration = duration;
            StartDay = startDay;
            Progress = progress;
            Status = status;
            EndDay = endDay;
        }

        public GoalTargets Preview(int plannedSeats)
        {
            if (plannedSeats < 2 || plannedSeats > 5) throw new ArgumentOutOfRangeException(nameof(plannedSeats));
            return new GoalTargets(Duration, Math.Max(Progress.MaxSeats, plannedSeats));
        }

        internal GoalAttempt Update(GoalPeriod period, GoalStatus status, int day) =>
            new GoalAttempt(Id, Kind, Duration, StartDay, period, status,
                status == GoalStatus.Active ? (int?)null : day);

        // Only compare successful attempts under the same rules. Never round rates.
        internal bool Beats(GoalAttempt old)
        {
            var p = Progress;
            var q = old.Progress;
            return Kind switch
            {
                GoalKind.Team or GoalKind.Growth => p.Days < q.Days,
                GoalKind.Volume => p.Completed > q.Completed,
                GoalKind.Profit => p.Net > q.Net,
                GoalKind.Comfort => (long)p.Completed * q.Visits > (long)q.Completed * p.Visits,
                GoalKind.Regular => (long)p.Regular * q.Completed > (long)q.Regular * p.Completed,
                GoalKind.Quality => (long)p.Satisfaction * q.Completed > (long)q.Satisfaction * p.Completed,
                GoalKind.Request => (long)p.Met * q.Requests > (long)q.Met * p.Requests,
                GoalKind.Black => false, // Count successes; retain the first date.
                _ => throw new ArgumentOutOfRangeException()
            };
        }
    }

    internal interface IGoalProgress
    {
        int Day { get; }
        GoalPeriod Current { get; }
        GoalPeriod Previous { get; }
        int NewGuests(bool previous = false);
        IReadOnlyList<GoalAttempt> Finished { get; }
        IReadOnlyDictionary<Badge, int> Unlocked { get; }
        Badge? Title { get; }
        IReadOnlyList<Badge> LastAwards { get; }
        IReadOnlyList<GoalAttempt> LastResults { get; }
        (GoalAttempt Best, int Wins) Record(GoalKind kind, int duration, int seats);
        GoalAttempt Active(int duration);
    }

    internal sealed class GoalSession : IGoalProgress
    {
        private readonly DailyLedger ledger;
        private readonly GoalHistory history;
        private readonly Dictionary<int, GoalAttempt> active = new Dictionary<int, GoalAttempt>();
        private readonly List<GoalAttempt> finished = new List<GoalAttempt>();
        private readonly Dictionary<(int, GoalKind, int, int), (GoalAttempt Best, int Wins)> records =
            new Dictionary<(int, GoalKind, int, int), (GoalAttempt, int)>();
        private long lastId;
        internal long NextId => checked(lastId + 1);

        internal GoalSession(DailyLedger ledger, int rosterSize)
        {
            this.ledger = ledger;
            history = new GoalHistory(rosterSize);
            Finished = finished.AsReadOnly();
        }

        public int Day => history.Day;
        public GoalPeriod Current => history.Current;
        public GoalPeriod Previous => history.Previous;
        public int NewGuests(bool previous = false) => history.NewGuests(previous);
        public IReadOnlyList<GoalAttempt> Finished { get; }
        public IReadOnlyDictionary<Badge, int> Unlocked => history.Unlocked;
        public Badge? Title { get; private set; }
        public IReadOnlyList<Badge> LastAwards { get; private set; } = Array.Empty<Badge>();
        public IReadOnlyList<GoalAttempt> LastResults { get; private set; } = Array.Empty<GoalAttempt>();

        public (GoalAttempt Best, int Wins) Record(GoalKind kind, int duration, int seats) =>
            records.TryGetValue((GoalTargets.Version, kind, duration, seats), out var record) ? record : default;

        public GoalAttempt Active(int duration)
        {
            if (duration != 7 && duration != 30) throw new ArgumentOutOfRangeException(nameof(duration));
            return active.TryGetValue(duration, out var attempt) ? attempt : null;
        }

        public bool CanStart(GoalKind kind, int duration) =>
            ledger.IsGoalMorning && Active(duration) == null &&
            history.CanStart(kind, duration, ledger.HiredOn.Keys.Select(ledger.TrainingOf).ToArray());

        public GoalAttempt Start(GoalKind kind, int duration)
        {
            if (!CanStart(kind, duration)) throw new InvalidOperationException("この目標は選択できません。");
            var attempt = new GoalAttempt(checked(++lastId), kind, duration, ledger.NextDay, history.Last(0));
            active.Add(duration, attempt);
            return attempt;
        }

        public GoalAttempt Abandon(int duration, long id)
        {
            var attempt = Active(duration);
            if (!ledger.IsGoalMorning || attempt == null || attempt.Id != id)
                throw new InvalidOperationException("放棄できる目標がありません。");
            var result = attempt.Update(attempt.Progress, GoalStatus.Abandoned, ledger.NextDay);
            Finish(result);
            return result;
        }

        public void SelectTitle(Badge? title)
        {
            if (!ledger.IsGoalMorning || (title.HasValue && !Unlocked.ContainsKey(title.Value)))
                throw new InvalidOperationException("称号を選択できません。");
            Title = title;
        }

        internal void Settle(GoalDay day)
        {
            if (day.Day == Day) return;
            LastAwards = history.Append(day);
            var results = new List<GoalAttempt>(2);
            Update(7);
            Update(30);
            LastResults = results.AsReadOnly();

            void Update(int duration)
            {
                var attempt = Active(duration);
                if (attempt == null) return;
                var progress = history.Last(day.Day - attempt.StartDay + 1);
                var result = attempt.Update(progress, progress.Judge(attempt.Kind, duration), day.Day);
                results.Add(result);
                if (result.Status == GoalStatus.Active) active[duration] = result;
                else Finish(result);
            }
        }

        private void Finish(GoalAttempt result)
        {
            active.Remove(result.Duration);
            finished.Add(result);
            if (result.Status != GoalStatus.Achieved) return;
            var key = (result.Version, result.Kind, result.Duration, result.Progress.MaxSeats);
            records.TryGetValue(key, out var old);
            var best = old.Best == null || result.Beats(old.Best) ? result : old.Best;
            records[key] = (best, old.Wins + 1);
        }
    }
}
