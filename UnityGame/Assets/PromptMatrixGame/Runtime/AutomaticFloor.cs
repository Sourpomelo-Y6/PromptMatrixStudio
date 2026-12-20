using System;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal enum ServiceMode : byte { Manual, SemiAutomatic, Automatic }

    internal sealed partial class ManualFloor
    {
        private readonly string[] interactionOrder;
        private readonly Func<string, string, bool> matches;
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

        private bool AssignWaiting()
        {
            while (HasRoom)
            {
                var v = Queue.First();
                int seat = Enumerable.Range(1, SeatCount).First(i => Occupied.All(x => x.Seat != i));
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
            bool adapt = state.LastReaction == "confused" || state.LastReaction == "refuse";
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
            string preferred = adapt || state.RecoveryOnly ? NormalPlayRulesV2.Match : NormalPlayRulesV2.Direct;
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
