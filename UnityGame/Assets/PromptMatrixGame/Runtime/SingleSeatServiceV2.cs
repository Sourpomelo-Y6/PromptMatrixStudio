using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;

namespace PromptMatrixGame
{
    internal sealed class ServiceReceiptV2
    {
        public Guid Id { get; }
        public string CustomerId { get; }
        public string EmployeeId { get; }
        public string InteractionId { get; }
        public string Customer { get; }
        public string Employee { get; }
        public string Interaction { get; }
        public bool Matches { get; }
        public NormalPlayEndV2 End { get; }
        public int Turns { get; }
        public NormalPlayScoreV2 Score { get; }
        public bool Cancelled => End == NormalPlayEndV2.Cancelled;
        public int? Satisfaction => Score?.Total;
        public int BaseFee => Score?.BaseFee ?? 0;
        public int Fee => Score?.Fee ?? 0;

        internal ServiceReceiptV2(Guid id, DemoSession session)
        {
            if (session.State != PlayState.Finished || session.Rule2 == null)
                throw new InvalidOperationException("未読または進行中の接客です。");
            Id = id;
            CustomerId = session.Customer.character_id;
            EmployeeId = session.Employee.character_id;
            InteractionId = session.Interaction.interaction_type_id;
            Customer = session.Customer.name;
            Employee = session.Employee.name;
            Interaction = session.Interaction.name;
            Matches = session.NormalPlayMatches;
            End = session.Rule2.State.End;
            Turns = session.TurnCount;
            if (!session.Rule2.TryScore(Turns, out var score) && !(Cancelled && Turns == 0))
                throw new InvalidOperationException("接客結果を採点できません。");
            Score = score;
        }
    }

    // In-memory only until the rule-2 checkpoint store is connected.
    internal sealed class SingleSeatServiceV2 : IDisposable
    {
        private readonly Character[] guests;
        private readonly List<ServiceReceiptV2> history = new List<ServiceReceiptV2>();
        private readonly Dictionary<Guid, ServiceReceiptV2> receipts = new Dictionary<Guid, ServiceReceiptV2>();
        private int nextCustomer;
        private Character waiting;
        private bool disposed;

        internal DemoSession Session { get; }
        public ServicePhase Phase { get; private set; } = ServicePhase.Waiting;
        public Guid? ActiveId { get; private set; }
        public bool SeatOccupied => ActiveId.HasValue;
        public bool CanLeave => Phase == ServicePhase.Waiting || Phase == ServicePhase.Complete;
        public ServiceReceiptV2 Pending { get; private set; }
        public IReadOnlyList<ServiceReceiptV2> History { get; }
        public int CompletedCount => history.Count(r => !r.Cancelled);
        public int Sales => history.Sum(r => r.Fee);
        // Each handler captures this value when its control is rendered.
        public long Revision { get; private set; }

        public SingleSeatServiceV2(DemoSession source)
        {
            if (!source.Independent || !source.IsRuleV2 || !source.IsNormalPlay)
                throw new ArgumentException("版4・ルール版2の通常交流が必要です。", nameof(source));
            Session = source.NewSelection();
            guests = Session.Guests;
            History = history.AsReadOnly();
        }

        private bool Accept(long revision, ServicePhase phase) =>
            !disposed && revision == Revision && Phase == phase;

        public bool ReceiveCustomer(long revision)
        {
            if (disposed || revision != Revision || !CanLeave || guests.Length == 0) return false;
            var guest = guests[nextCustomer];
            if (!Session.Select(Session.Employee, guest, Session.Interaction)) return false;
            waiting = guest;
            nextCustomer = (nextCustomer + 1) % guests.Length;
            Phase = ServicePhase.Seating;
            Revision++;
            return true;
        }

        public bool TurnAway(long revision)
        {
            if (!Accept(revision, ServicePhase.Seating)) return false;
            waiting = null;
            Phase = ServicePhase.Waiting;
            Revision++;
            return true;
        }

        public bool Seat(long revision, Character employee, Interaction interaction)
        {
            if (!Accept(revision, ServicePhase.Seating) || !Session.Select(employee, waiting, interaction)
                || !Session.Start()) return false;
            ActiveId = Guid.NewGuid();
            waiting = null;
            Phase = ServicePhase.Serving;
            Revision++;
            return true;
        }

        public bool Play(long revision, string action) =>
            Advance(revision, PlayState.Playing, () => Session.Play(action));

        public bool ReadResult(long revision) =>
            Advance(revision, PlayState.Result, Session.AdvanceResult);

        public bool Finish(long revision) =>
            Advance(revision, PlayState.Playing, Session.Finish);

        private bool Advance(long revision, PlayState required, Func<bool> operation)
        {
            if (!Accept(revision, ServicePhase.Serving) || Session.State != required || !operation()) return false;
            // Even the last turn remains a Result until the host acknowledges its final page.
            if (Session.State == PlayState.Finished)
            {
                Pending = new ServiceReceiptV2(ActiveId.Value, Session);
                Phase = ServicePhase.Checkout;
            }
            Revision++;
            return true;
        }

        public ServiceReceiptV2 Settle(Guid id)
        {
            if (disposed) return null;
            if (receipts.TryGetValue(id, out var recorded)) return recorded;
            if (Phase != ServicePhase.Checkout || ActiveId != id || Pending?.Id != id) return null;
            var receipt = Pending;
            receipts.Add(id, receipt);
            history.Add(receipt);
            Pending = null;
            ActiveId = null;
            Session.ChooseParticipants();
            Phase = ServicePhase.Complete;
            Revision++;
            return receipt;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Session.Dispose();
        }
    }
}
