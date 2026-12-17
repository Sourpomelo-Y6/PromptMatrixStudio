using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;

namespace PromptMatrixGame
{
    internal enum ServicePhase { Waiting, Seating, Serving, Checkout, Complete }

    internal sealed class ServiceReceipt
    {
        public Guid Id { get; }
        public string CustomerId { get; }
        public string EmployeeId { get; }
        public string InteractionId { get; }
        public string Customer { get; }
        public string Employee { get; }
        public NormalPlayEnd End { get; }
        public bool Matches { get; }
        public int NormalCount { get; }
        public int ConfusedCount { get; }
        public int AffinityPoints => Matches ? 10 : 0;
        public int ReactionPoints => (NormalCount - ConfusedCount) * 10;
        public int EndPoints => End == NormalPlayEnd.Stamina ? -10 : End == NormalPlayEnd.Manual ? -15 : 0;
        public bool Cancelled => NormalCount + ConfusedCount == 0;
        public int? Satisfaction => Cancelled ? (int?)null : Math.Max(0, Math.Min(100, 50 + AffinityPoints + ReactionPoints + EndPoints));
        public int Fee => Satisfaction.HasValue ? FeeFor(Satisfaction.Value) : 0;

        public ServiceReceipt(Guid id, string customerId, string employeeId, string interactionId, string customer, string employee,
            bool matches, NormalPlayEnd end, int normalCount, int confusedCount)
        {
            Id = id;
            CustomerId = customerId;
            EmployeeId = employeeId;
            InteractionId = interactionId;
            Customer = customer;
            Employee = employee;
            End = end;
            Matches = matches;
            NormalCount = normalCount;
            ConfusedCount = confusedCount;
        }

        internal static int FeeFor(int satisfaction) => satisfaction < 40 ? 400 : satisfaction < 60 ? 500 : 600;
    }

    internal sealed class SingleSeatService
    {
        private DemoSession play;
        internal DemoSession Session => play;
        private readonly Dictionary<Guid, ServiceReceipt> receipts = new Dictionary<Guid, ServiceReceipt>();
        private readonly ServiceSaveStore store;
        private readonly List<ServiceReceipt> history = new List<ServiceReceipt>();
        private int generation;
        private int nextCustomer;
        private Guid? activeId;
        public ServicePhase Phase { get; private set; }
        public ServiceReceipt Pending { get; private set; }
        public ServiceReceipt LastReceipt { get; private set; }
        public string SaveError { get; private set; }
        public bool ReloadRequired { get; private set; }
        public bool SeatOccupied => activeId.HasValue;
        public bool CanLeave => Phase == ServicePhase.Waiting || Phase == ServicePhase.Complete;
        public int Sales => receipts.Values.Sum(receipt => receipt.Fee);
        public int CompletedCount => receipts.Values.Count(receipt => !receipt.Cancelled);

        public SingleSeatService(DemoSession play, ServiceSaveStore store)
        {
            this.play = play.Independent ? play.NewSelection() : play;
            this.store = store;
            var saved = store.Load();
            if (saved == null) return;
            generation = saved.Generation;
            nextCustomer = saved.NextCustomer;
            history.AddRange(saved.Receipts);
            foreach (var receipt in history) receipts.Add(receipt.Id, receipt);
            LastReceipt = history.LastOrDefault();
            Phase = ServicePhase.Complete;
            if (saved.Active != null)
            {
                try { saved.Active.Restore(this.play); }
                catch { this.play.Dispose(); throw; }
                activeId = Guid.ParseExact(saved.Active.id, "N");
                Phase = ServicePhase.Serving;
                PrepareCheckout();
            }
        }

        public bool ReceiveCustomer()
        {
            if (!CanLeave || !play.SupportsService || play.Guests.Length == 0) return false;
            play.ChooseParticipants();
            var customer = play.Guests[nextCustomer];
            play.Select(play.Employee, customer, play.Interaction);
            nextCustomer = (nextCustomer + 1) % play.Guests.Length;
            Phase = ServicePhase.Seating;
            return true;
        }

        public bool TurnAway()
        {
            if (Phase != ServicePhase.Seating) return false;
            SaveError = null;
            Phase = ServicePhase.Waiting;
            return true;
        }

        public bool Seat()
        {
            if (Phase != ServicePhase.Seating) return false;
            if (play.Independent) return Commit(Guid.NewGuid(), candidate => candidate.Start());
            if (!play.Start()) return false;
            activeId = Guid.NewGuid();
            Phase = ServicePhase.Serving;
            return true;
        }

        // Each successful checkpoint replaces the session. A stale button therefore
        // cannot advance a later turn, even if the same action is available again.
        internal bool Advance(DemoSession expected, Func<DemoSession, bool> operation)
        {
            if (Phase != ServicePhase.Serving || expected != play || !activeId.HasValue) return false;
            if (play.Independent) return Commit(activeId.Value, operation);
            if (!operation(play)) return false;
            PrepareCheckout();
            return true;
        }

        private bool Commit(Guid id, Func<DemoSession, bool> operation)
        {
            if (ReloadRequired) return false;
            SaveError = null;
            var candidate = play.NewSelection();
            var saved = false;
            try
            {
                if (activeId.HasValue)
                    ServiceSaveStore.ActiveVisit.Capture(id, play).Restore(candidate);
                if (!operation(candidate))
                {
                    SaveError = candidate.Message;
                    return false;
                }
                store.Save(generation, play.Guests[nextCustomer].character_id, history,
                    ServiceSaveStore.ActiveVisit.Capture(id, candidate));
                saved = true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                ReloadRequired = ex is ServiceSaveConflictException;
                SaveError = "接客を保存できません：" + ex.Message;
                return false;
            }
            finally
            {
                if (!saved) candidate.Dispose();
            }
            play.Dispose();
            play = candidate;
            generation++;
            activeId = id;
            Phase = ServicePhase.Serving;
            SaveError = null;
            PrepareCheckout();
            return true;
        }

        public void PrepareCheckout()
        {
            if (Phase != ServicePhase.Serving || play.State != PlayState.Finished) return;
            var turns = play.NormalPlayHistory;
            Pending = new ServiceReceipt(activeId.Value, play.Customer.character_id, play.Employee.character_id,
                play.Interaction.interaction_type_id, play.Customer.name, play.Employee.name, play.NormalPlayMatches, play.End,
                turns.Count(turn => turn.Draw.ReactionId == NormalPlayRules.Normal),
                turns.Count(turn => turn.Draw.ReactionId == NormalPlayRules.Confused));
            SaveError = null;
            Phase = ServicePhase.Checkout;
        }

        public ServiceReceipt Settle(Guid id)
        {
            if (receipts.TryGetValue(id, out var recorded)) return recorded;
            if (Phase != ServicePhase.Checkout || Pending?.Id != id || activeId != id) return null;
            var receipt = Pending;
            try { store.Save(generation, play.Guests[nextCustomer].character_id, history.Append(receipt)); }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                ReloadRequired = ex is ServiceSaveConflictException;
                SaveError = "精算を保存できません：" + ex.Message;
                return null;
            }
            generation++;
            SaveError = null;
            ReloadRequired = false;
            history.Add(receipt);
            receipts.Add(id, receipt);
            LastReceipt = receipt;
            Pending = null;
            activeId = null;
            Phase = ServicePhase.Complete;
            play.ChooseParticipants();
            return receipt;
        }
    }
}
