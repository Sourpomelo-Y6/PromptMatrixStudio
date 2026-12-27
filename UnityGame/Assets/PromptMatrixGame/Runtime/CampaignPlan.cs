using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal enum CampaignSeason { Spring, Summer, Autumn, Winter }
    internal enum CampaignIssue { None, NoNewGuests, NoRegulars, OutsideEvent, EventFull, InsufficientFunds }

    internal readonly struct CampaignCalendar
    {
        public CampaignSeason Season { get; }
        public int SeasonDay { get; }
        public bool Active => SeasonDay >= 28;
        public bool Announced => SeasonDay >= 21 && !Active;
        public int EventSlots => Active ? (Season == CampaignSeason.Summer ? 4 : 3) : 0;

        public CampaignCalendar(int day)
        {
            if (day < 1) throw new ArgumentOutOfRangeException(nameof(day));
            Season = (CampaignSeason)(((day - 1) / 30) % 4);
            SeasonDay = (day - 1) % 30 + 1;
        }
    }

    internal readonly struct CampaignArrival
    {
        public int Time { get; }
        public string Guest { get; }
        public string Preferred { get; }
        public ArrivalSource Source { get; }

        internal CampaignArrival(int time, string guest, string preferred, ArrivalSource source)
        {
            Time = time;
            Guest = guest;
            Preferred = preferred;
            Source = source;
        }
    }

    // A preview never posts costs. Recheck funding with the final opening quote.
    internal sealed class CampaignPlan
    {
        public const int Limit = 5;
        public const int Reserve = CampaignCharge.Reserve;
        public const int EventPrice = 300;
        public ArrivalPlan Natural { get; }
        public ArrivalPlan Forecast { get; }
        public CampaignCharge Charge => new CampaignCharge(Ad, Spread, AdCost, EventCost);
        public IReadOnlyList<CampaignArrival> Arrivals { get; }
        public CampaignAd Ad { get; }
        public bool Spread { get; }
        public bool EventRequested { get; }
        public bool EventFallback { get; }
        public int AdCount { get; }
        public int EventCount { get; }
        public int Trimmed { get; }
        public int AdCost { get; }
        public int EventCost => EventCount == 0 ? 0 : EventPrice;
        public int Total => AdCost + EventCost;
        public ArrivalKind StaffingKind => Arrivals.Count >= 10 ? ArrivalKind.Busy : Natural.Kind;
        public CampaignIssue Issue { get; }

        internal CampaignPlan(ArrivalPlan natural, List<CampaignArrival> visits, CampaignAd ad,
            bool spread, int price, bool participate, bool fallback, CampaignIssue issue)
        {
            Natural = natural;
            Ad = ad;
            Spread = spread;
            AdCost = price;
            EventRequested = participate;
            EventFallback = fallback;
            Issue = issue;
            // Stable sort preserves the natural order, then ad, then event within a tick.
            Arrivals = Array.AsReadOnly(visits.OrderBy(v => v.Time).ToArray());
            Forecast = visits.Count == natural.Times.Count ? natural : new ArrivalPlan(natural,
                Arrivals.Select(v => v.Time).ToArray(), Arrivals.Select(v => v.Guest).ToArray(),
                Arrivals.Select(v => v.Preferred).ToArray());
            AdCount = visits.Count(v => v.Source == ArrivalSource.Advertisement);
            EventCount = visits.Count - natural.Times.Count - AdCount;
            Trimmed = participate ? new CampaignCalendar(natural.Day).EventSlots - EventCount : 0;
        }

        public CampaignIssue Check(long balance, long openingCost)
        {
            if (openingCost < 0) throw new ArgumentOutOfRangeException(nameof(openingCost));
            if (Issue != CampaignIssue.None) return Issue;
            // No campaign must leave the ordinary deficit recovery rules untouched.
            return Total > 0 && (balance < openingCost || balance - openingCost < Reserve + Total)
                ? CampaignIssue.InsufficientFunds : CampaignIssue.None;
        }
    }

    // Capture the natural forecast once. Manual shift edits do not change this snapshot.
    internal sealed class CampaignMorning
    {
        private readonly ArrivalPlan natural;
        private readonly uint seed;
        private readonly string[] all, fresh, regular;
        private readonly Dictionary<string,string> preferences;
        private readonly int earlyCapacity, lateCapacity;
        public CampaignCalendar Calendar { get; }
        public bool EventUsesGeneralPool => Calendar.Active && ((Calendar.Season == CampaignSeason.Spring && fresh.Length == 0)
            || (Calendar.Season == CampaignSeason.Autumn && regular.Length == 0));

        public static CampaignMorning FromHistory(uint seed, ArrivalPlan natural, IEnumerable<string> roster,
            OpeningConditions morning, IReadOnlyList<DailyResult> history, int seats, StaffingAdvice forecast)
        {
            if (natural.Day != morning.Day || history.Count != morning.Day - 1)
                throw new ArgumentException("来店履歴と営業日が一致しません。");
            // Include customers who left without receiving service.
            var ids = roster.ToArray();
            var unseen = new HashSet<string>(ids, StringComparer.Ordinal);
            foreach (var day in history)
            {
                foreach (var visit in day.Visits) unseen.Remove(visit.Guest);
                if (unseen.Count == 0) break;
            }
            var seen = new HashSet<string>(ids.Where(g => !unseen.Contains(g)), StringComparer.Ordinal);
            return new CampaignMorning(seed, natural, ids, seen, g => morning.RegularSince(g).HasValue,
                morning.Preferred, seats, forecast.EarlyCount, forecast.LateCount);
        }

        internal CampaignMorning(uint seed, ArrivalPlan natural, IEnumerable<string> roster,
            ISet<string> previouslyVisited, Func<string,bool> isRegular, Func<string,string> preferred,
            int seats, int forecastEarly, int forecastLate)
        {
            this.natural = natural ?? throw new ArgumentNullException(nameof(natural));
            if (seats < 2 || seats > 5) throw new ArgumentOutOfRangeException(nameof(seats));
            if (forecastEarly < 0 || forecastLate < 0) throw new ArgumentException("勤務人数が不正です。");
            if (previouslyVisited == null || preferred == null) throw new ArgumentNullException(
                previouslyVisited == null ? nameof(previouslyVisited) : nameof(preferred));
            this.seed = seed;
            Calendar = new CampaignCalendar(natural.Day);
            earlyCapacity = 2 * Math.Min(seats, forecastEarly);
            lateCapacity = 2 * Math.Min(seats, forecastLate);
            all = roster.ToArray();
            if (all.Any(string.IsNullOrWhiteSpace) || all.Distinct(StringComparer.Ordinal).Count() != all.Length ||
                natural.Guests.Except(all, StringComparer.Ordinal).Any())
                throw new ArgumentException("自然来店と客名簿が一致しません。", nameof(roster));
            preferences = all.ToDictionary(g => g, preferred, StringComparer.Ordinal);
            regular = all.Where(isRegular).ToArray();
            fresh = all.Where(g => !previouslyVisited.Contains(g) && !isRegular(g)).ToArray();
        }

        public CampaignPlan Preview(CampaignAd ad, bool participate = false, bool spread = false)
        {
            if (spread && ad != CampaignAd.Flyer) throw new ArgumentException("分散はチラシ専用です。");
            (int price, int min, int range, string[] pool) = ad switch
            {
                CampaignAd.None => (0, 0, 1, all),
                CampaignAd.Flyer => (300, 1, 2, all),
                CampaignAd.Social => (300, 2, 2, fresh),
                CampaignAd.Regulars => (250, 1, 2, regular),
                CampaignAd.Large => (600, 3, 3, all),
                _ => throw new ArgumentOutOfRangeException(nameof(ad))
            };
            var visits = natural.Times.Select((t,i) => new CampaignArrival(t, natural.Guests[i],
                natural.PreferredEmployees[i], ArrivalSource.Natural)).ToList();
            CampaignPlan Result(CampaignIssue issue, bool fallback = false) =>
                new CampaignPlan(natural, visits, ad, spread, price, participate, fallback, issue);

            if (pool.Length == 0)
            {
                price = 0;
                return Result(ad == CampaignAd.Social ? CampaignIssue.NoNewGuests : CampaignIssue.NoRegulars);
            }
            var ads = new Draws(seed, natural.Day, 0xA341316Cu);
            int count = min + ads.Next(range);
            for (int i = 0; i < count; i++)
            {
                string guest = pool[ads.Next(pool.Length)];
                int time = ads.Next(17);
                visits.Add(new CampaignArrival(spread ? SpreadTime(visits) : time, guest,
                    preferences[guest], ArrivalSource.Advertisement));
            }
            if (!participate) return Result(CampaignIssue.None);
            if (!Calendar.Active) return Result(CampaignIssue.OutsideEvent);
            if (count == CampaignPlan.Limit) return Result(CampaignIssue.EventFull);
            var events = new Draws(seed, natural.Day, 0xC8013EA4u);
            var targets = EventUsesGeneralPool ? all : Calendar.Season switch
            {
                CampaignSeason.Spring => fresh,
                CampaignSeason.Autumn => regular,
                _ => all
            };
            int slots = Math.Min(Calendar.EventSlots, CampaignPlan.Limit - count);
            for (int i = 0; i < slots; i++)
            {
                string guest = targets[events.Next(targets.Length)];
                int time = Calendar.Season == CampaignSeason.Winter ? 2 + 6 * i : events.Next(17);
                visits.Add(new CampaignArrival(time, guest, preferences[guest], ArrivalSource.Event));
            }
            return Result(CampaignIssue.None, EventUsesGeneralPool);
        }

        private int SpreadTime(List<CampaignArrival> visits)
        {
            int first = visits.Count(v => v.Time < 8);
            bool early = earlyCapacity - first > lateCapacity - (visits.Count - first);
            return Enumerable.Range(early ? 0 : 8, early ? 8 : 9)
                .OrderBy(t => visits.Count(v => Math.Abs(v.Time - t) <= 2)).First();
        }

        // Fixed integer sequence for replay across runtimes. Separate domains for ads and events.
        private struct Draws
        {
            private uint state;
            public Draws(uint seed, int day, uint domain)
            {
                // Mix adjacent business seeds before the first (slot count) draw.
                unchecked
                {
                    uint x = (seed ^ domain) + (uint)day * 0x9E3779B9u;
                    x = (x ^ (x >> 16)) * 0x85EBCA6Bu;
                    x = (x ^ (x >> 13)) * 0xC2B2AE35u;
                    state = x ^ (x >> 16);
                }
            }

            public int Next(int bound)
            {
                unchecked
                {
                    uint n = (uint)bound;
                    uint threshold = (0u - n) % n;
                    while (true)
                    {
                        state = state * 1664525u + 1013904223u;
                        ulong product = (ulong)state * n;
                        if ((uint)product >= threshold) return (int)(product >> 32);
                    }
                }
            }
        }
    }
}
