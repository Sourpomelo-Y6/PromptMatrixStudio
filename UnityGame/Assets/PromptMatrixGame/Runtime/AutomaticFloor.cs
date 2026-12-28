using System;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal enum ServicePolicy : byte { Standard = 0, Turnover = 1, UnitPrice = 2 }
    internal enum ServiceMode : byte { Manual, SemiAutomatic, Automatic }

    internal enum RecommendationReason : byte { None, OnlyAvailable, Affinity, Skill, EmployeeId, RegularPreference, FewerCompletions }
    internal enum PreferenceFallback : byte { None, Busy, Absent, NoInteraction, ManualChoice, BeforeShift, ShiftEnded, DayOff, NeedsRest }

    internal interface IVisitHistory
    {
        int PreviousVisits(string guest);
        bool IsRegular(string guest);
    }

    internal interface ICustomerSeating
    {
        int Completed(string employee);
        (int Stars, int Points) Affinity(string employee, string guest);
    }

    internal sealed class SeatAdvice
    {
        public string Employee { get; }
        public string Initial { get; }
        public string SkilledInteraction { get; }
        public RecommendationReason Reason { get; }

        public string PreferredEmployee { get; }
        public PreferenceFallback Fallback { get; }

        internal SeatAdvice(string employee, string initial, string skill, RecommendationReason reason,
            string preferred, PreferenceFallback fallback)
        {
            Employee = employee;
            Initial = initial;
            SkilledInteraction = skill;
            Reason = reason;
            PreferredEmployee = preferred;
            Fallback = fallback;
        }
    }

    internal sealed partial class ManualFloor
    {
        internal ICustomerSeating CustomerSeating { get; private set; }
        private readonly string[] interactionOrder;
        private readonly Func<string, string, bool> matches;
        public ServicePolicy Policy { get; }
        public ServiceMode Mode { get; private set; }
        public bool Running { get; private set; }
        private Guid? pendingIntervention;

        private bool Manual(FloorVisit v) => Mode == ServiceMode.Manual || v.Intervening;
        private bool AtBoundary => Occupied.All(v => v.Phase == PlayPhaseV3.Ready && v.Reservation == null);
        private bool CanRun => Mode != ServiceMode.Manual && !Finished && !ReloadRequired &&
            !CanSeat && AtBoundary && !Occupied.Any(Manual);

        public bool ChangeMode(long revision, ServiceMode mode)
        {
            if (!Current(revision) || Finished || !AtBoundary || mode == Mode ||
                !Enum.IsDefined(typeof(ServiceMode), mode) ||
                (mode == ServiceMode.Automatic && interactionOrder.Length == 0)) return false;
            Pause();
            if (storage != null) return Commit(new Command(Operation.Mode, mode: mode));
            Mode = mode;
            if (mode == ServiceMode.Manual)
                foreach (var v in Occupied) v.Intervening = false;
            return Changed();
        }

        public bool Intervene(long revision, Guid id, bool manual = true)
        {
            var v = Find(id);
            if (revision != Revision || ReloadRequired || Mode == ServiceMode.Manual ||
                v?.Status != VisitStatus.Seated || v.Intervening == manual ||
                v.Phase != PlayPhaseV3.Ready || v.Reservation != null) return false;
            Pause();
            if (advancing)
            {
                if (!manual || pendingIntervention.HasValue) return false;
                pendingIntervention = id;
                return true;
            }
            if (storage != null) return Commit(new Command(manual ? Operation.TakeOver : Operation.Resume, id));
            v.Intervening = manual;
            return Changed();
        }

        // The host calls Pump once per update. Never persist continuous play across loads.
        public bool Run(long revision)
        {
            if (!Current(revision) || !CanRun) return false;
            Running = true;
            return true;
        }

        public void Pause() => Running = false;

        public bool Pump()
        {
            if (!Running || advancing) return false;
            if (!CanRun) { Pause(); return false; }
            return Advance(Revision);
        }

        private Func<string, string, bool> IsSkilled { get; set; }
        private Func<string, string> Preferred { get; set; }
        public bool RegularsEnabled => Preferred != null;
        public bool GrowthEnabled => IsSkilled != null;

        // Session construction checks the initial action without drawing a reaction or loading art.
        public SeatAdvice Recommend(Guid id, string initial = null)
        {
            if (!GrowthEnabled || !HasRoom || ReloadRequired) return null;
            var visit = Find(id);
            if (visit?.Status != VisitStatus.Waiting || Remaining(visit) <= 0) return null;
            if (initial != null && interactionOrder.Length > 0 && !interactionOrder.Contains(initial)) return null;
            var choices = initial == null ? interactionOrder : new[] { initial };
            var candidates = new System.Collections.Generic.List<(string Employee, string First, string Skill, int Stars, int Load)>();
            var customers = CustomerSeating;
            foreach (var employee in employees)
            {
                if (!OnDuty(employee)) continue;
                if (Occupied.Any(v => v.Employee == employee)) continue;
                string first = null, skill = null;
                foreach (var interaction in choices)
                {
                    bool trained = IsSkilled(employee, interaction);
                    if (first != null && (!trained || (skill != null && string.CompareOrdinal(skill, interaction) <= 0)))
                        continue;
                    try { StartSession(visit, employee, interaction); }
                    catch (InvalidDataException) { continue; }
                    first ??= interaction;
                    if (trained) skill = interaction;
                }
                if (first != null)
                {
                    int stars = customers?.Affinity(employee, visit.Guest).Stars ?? (matches(employee, visit.Guest) ? 1 : 0);
                    candidates.Add((employee, first, skill, stars, customers?.Completed(employee) ?? 0));
                }
            }
            if (candidates.Count == 0) return null;
            var preferred = Preferred?.Invoke(visit.Guest);
            var ranked = candidates.OrderByDescending(c => c.Employee == preferred)
                .ThenByDescending(c => c.Stars).ThenByDescending(c => c.Skill != null)
                .ThenBy(c => c.Load)
                .ThenBy(c => c.Employee, StringComparer.Ordinal).ToArray();
            var best = ranked[0];
            var reason = best.Employee == preferred ? RecommendationReason.RegularPreference :
                ranked.Length == 1 ? RecommendationReason.OnlyAvailable :
                best.Stars != ranked[1].Stars ? RecommendationReason.Affinity :
                best.Skill != null && ranked[1].Skill == null ? RecommendationReason.Skill :
                best.Load != ranked[1].Load ? RecommendationReason.FewerCompletions :
                RecommendationReason.EmployeeId;
            var fallback = preferred == null || best.Employee == preferred ? PreferenceFallback.None :
                !employees.Contains(preferred) ? PreferenceFallback.Absent :
                !OnDuty(preferred) ? Schedule.Shifts[preferred].StatusAt(Time) switch
                {
                    ShiftStatus.BeforeShift => PreferenceFallback.BeforeShift,
                    ShiftStatus.Ended => PreferenceFallback.ShiftEnded,
                    ShiftStatus.Off => PreferenceFallback.DayOff,
                    ShiftStatus.NeedsRest => PreferenceFallback.NeedsRest,
                    _ => throw new InvalidOperationException()
                } :
                Occupied.Any(v => v.Employee == preferred) ? PreferenceFallback.Busy :
                PreferenceFallback.NoInteraction;
            return new SeatAdvice(best.Employee, best.First, best.Skill, reason, preferred, fallback);
        }

        private bool AssignWaiting()
        {
            while (HasRoom)
            {
                var v = Queue.First();
                int seat = Enumerable.Range(1, SeatCount).First(i => Occupied.All(x => x.Seat != i));
                if (GrowthEnabled)
                {
                    var advice = Recommend(v.Id);
                    if (advice == null) break; // No valid assignment yet. Keep the original deadline.
                    Assign(v, seat, advice.Employee, advice.Initial);
                    v.Advice = advice;
                    continue;
                }
                var available = employees.Where(e => Occupied.All(x => x.Employee != e))
                    .OrderByDescending(e => matches(e, v.Guest)).ThenBy(e => e, StringComparer.Ordinal);
                foreach (string employee in available)
                {
                    foreach (string initial in interactionOrder)
                    {
                        try { Assign(v, seat, employee, initial); }
                        catch (InvalidDataException) { continue; } // No complete starting action.
                        break;
                    }
                    if (v.Status == VisitStatus.Seated) break;
                }
                if (v.Status == VisitStatus.Seated) continue;
                Error = $"客{v.Number}に開始可能な交流がありません。";
                return false;
            }
            return true;
        }

        private bool ChooseAutomatic(FloorVisit v)
        {
            var play = v.Session;
            var state = play.State;
            bool adapt = Policy == ServicePolicy.Standard &&
                (state.LastReaction == "confused" || state.LastReaction == "refuse");
            if (adapt && !state.RecoveryOnly)
            {
                var target = interactionOrder.FirstOrDefault(i => play.CheckSwitch(i) == SwitchBlock.None);
                if (target != null)
                {
                    v.Switching = true;
                    v.Reservation = target;
                    return true;
                }
            }
            string preferred = adapt || state.RecoveryOnly || Policy != ServicePolicy.Standard
                ? NormalPlayRulesV2.Match : NormalPlayRulesV2.Direct;
            // Assignment has already run. New arrivals are not visible until the next step.
            if (Policy == ServicePolicy.Turnover && !state.RecoveryOnly && Queue.Any() &&
                play.CheckAction(NormalPlayRulesV2.Intense) == ActionBlockV2.None)
                preferred = NormalPlayRulesV2.Intense;
            v.Reservation = new[] { preferred }.Concat(NormalPlayRulesV2.Actions)
                .Append(NormalPlayRulesV2.Capture).FirstOrDefault(a => play.CheckAction(a) == ActionBlockV2.None);
            if (v.Reservation != null) return true;
            Error = $"席{v.Seat}に実行可能な行動がありません。";
            return false;
        }

        private bool StepAutomatic()
        {
            if (Mode == ServiceMode.Automatic && !AssignWaiting()) return false;
            foreach (var v in Occupied.Where(v => !Manual(v)))
                if (!ChooseAutomatic(v)) return false;
            return true;
        }
    }
}
