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

        public ServiceReceipt(Guid id, string customer, string employee, bool matches, NormalPlayEnd end, IReadOnlyList<NormalPlayTurn> turns)
        {
            Id = id;
            Customer = customer;
            Employee = employee;
            End = end;
            Matches = matches;
            NormalCount = turns.Count(turn => turn.Draw.ReactionId == NormalPlayRules.Normal);
            ConfusedCount = turns.Count(turn => turn.Draw.ReactionId == NormalPlayRules.Confused);
        }

        internal static int FeeFor(int satisfaction) => satisfaction < 40 ? 400 : satisfaction < 60 ? 500 : 600;
    }

    internal sealed class SingleSeatService
    {
        private readonly DemoSession play;
        private readonly Dictionary<Guid, ServiceReceipt> receipts = new Dictionary<Guid, ServiceReceipt>();
        private int nextCustomer;
        private Guid? activeId;
        public ServicePhase Phase { get; private set; }
        public ServiceReceipt Pending { get; private set; }
        public ServiceReceipt LastReceipt { get; private set; }
        public bool SeatOccupied => activeId.HasValue;
        public bool CanLeave => Phase == ServicePhase.Waiting || Phase == ServicePhase.Complete;
        public int Sales => receipts.Values.Sum(receipt => receipt.Fee);
        public int CompletedCount => receipts.Values.Count(receipt => !receipt.Cancelled);

        public SingleSeatService(DemoSession play) => this.play = play;

        public bool ReceiveCustomer()
        {
            if (!CanLeave || !play.IsNormalPlay || play.Customers.Length == 0) return false;
            play.ChooseParticipants();
            var customer = play.Customers[nextCustomer];
            play.Select(play.Employee, customer, play.Interaction);
            nextCustomer = (nextCustomer + 1) % play.Customers.Length;
            Phase = ServicePhase.Seating;
            return true;
        }

        public bool TurnAway()
        {
            if (Phase != ServicePhase.Seating) return false;
            Phase = ServicePhase.Waiting;
            return true;
        }

        public bool Seat()
        {
            if (Phase != ServicePhase.Seating || !play.Start()) return false;
            activeId = Guid.NewGuid();
            Phase = ServicePhase.Serving;
            return true;
        }

        public void PrepareCheckout()
        {
            if (Phase != ServicePhase.Serving || play.State != PlayState.Finished) return;
            Pending = new ServiceReceipt(activeId.Value, play.Customer.name, play.Employee.name, play.NormalPlayMatches, play.End, play.NormalPlayHistory);
            Phase = ServicePhase.Checkout;
        }

        public ServiceReceipt Settle(Guid id)
        {
            if (receipts.TryGetValue(id, out var recorded)) return recorded;
            if (Phase != ServicePhase.Checkout || Pending?.Id != id || activeId != id) return null;
            var receipt = Pending;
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
