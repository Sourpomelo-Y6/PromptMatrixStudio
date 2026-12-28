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
            if (session.State != PlayState.Finished || session.GaugeState == null)
                throw new InvalidOperationException("未読または進行中の接客です。");
            Id = id;
            CustomerId = session.Customer.character_id;
            EmployeeId = session.Employee.character_id;
            InteractionId = session.Interaction.interaction_type_id;
            Customer = session.Customer.name;
            Employee = session.Employee.name;
            Interaction = session.Interaction.name;
            Matches = session.NormalPlayMatches;
            End = session.GaugeState.End;
            Turns = session.TurnCount;
            var score = session.Score;
            if (score == null && !(Cancelled && Turns == 0))
                throw new InvalidOperationException("接客結果を採点できません。");
            Score = score;
        }
    }

    // The host supplies a save root for persistent service; null is for isolated simulations.
    internal sealed class SingleSeatServiceV2 : IDisposable
    {
        private readonly Character[] guests;
        private readonly List<ServiceReceiptV2> history = new List<ServiceReceiptV2>();
        private readonly Dictionary<Guid, ServiceReceiptV2> receipts = new Dictionary<Guid, ServiceReceiptV2>();
        private int nextCustomer;
        private Character waiting;
        private bool disposed;

        private readonly ServiceSaveStoreV2 store;
        private readonly DemoSession source;
        internal DemoSession Session { get; private set; }
        internal int Generation => store?.Generation ?? 0;
        internal ServiceSaveStoreV2 VerificationStore => store;
        public string SaveError { get; private set; }
        public bool ReloadRequired { get; private set; }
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

        public SingleSeatServiceV2(DemoSession source, string saveRoot = null)
        {
            if (!source.Independent || !source.UsesGauges || !source.IsNormalPlay)
                throw new ArgumentException("版4／5・ルール版2または3の通常交流が必要です。", nameof(source));
            this.source = source.NewSelection();
            this.source.FrozenProfiles = source.CaptureProfiles();
            if (saveRoot != null) store = new ServiceSaveStoreV2(this.source, saveRoot);
            Session = store == null ? this.source.NewSelection() : store.Load(this.source, history, out nextCustomer);
            foreach (var receipt in history) receipts.Add(receipt.Id, receipt);
            ActiveId = store?.ActiveId;
            if (ActiveId.HasValue) UpdatePhase();
            else if (history.Count != 0) Phase = ServicePhase.Complete;
            guests = Session.Guests;
            History = history.AsReadOnly();
        }

        private bool Accept(long revision, ServicePhase phase) =>
            !disposed && !ReloadRequired && revision == Revision && Phase == phase;

        public bool ReceiveCustomer(long revision)
        {
            if (disposed || ReloadRequired || revision != Revision || !CanLeave || guests.Length == 0) return false;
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
            SaveError = null;
            waiting = null;
            Phase = ServicePhase.Waiting;
            Revision++;
            return true;
        }

        public bool Seat(long revision, Character employee, Interaction interaction)
        {
            if (!Accept(revision, ServicePhase.Seating)) return false;
            return Commit(Guid.NewGuid(), play => play.Select(employee, waiting, interaction) && play.Start());
        }

        public bool Play(long revision, string action) =>
            Advance(revision, PlayState.Playing, play => play.Play(action));

        public bool Switch(long revision, string target) =>
            Advance(revision, PlayState.Playing, play => play.Switch(target));

        public bool ReadResult(long revision) =>
            Advance(revision, PlayState.Result, play => play.AdvanceResult());

        public bool Finish(long revision) =>
            Advance(revision, PlayState.Playing, play => play.Finish());

        private bool Advance(long revision, PlayState required, Func<DemoSession, bool> operation) =>
            Accept(revision, ServicePhase.Serving) && Session.State == required && Commit(ActiveId.Value, operation);

        private void RecordFailure(Exception ex)
        {
            ReloadRequired = ex is ServiceSaveConflictException;
            SaveError = ReloadRequired ? "営業セーブが変更されました。再読込してください。" : "営業を保存できません。" + ex.Message;
        }

        private bool Commit(Guid id, Func<DemoSession, bool> operation)
        {
            SaveError = null;
            DemoSession candidate = null;
            bool committed = false;
            try
            {
                // Discard all provisional turns and decoded textures if the checkpoint cannot be published.
                if (store != null) candidate = store.Resume(source);
                var play = candidate ?? Session;
                if (!operation(play))
                {
                    SaveError = play.Message;
                    return false;
                }
                store?.Commit(id, play, guests[nextCustomer].character_id, false);
                committed = true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                RecordFailure(ex);
                return false;
            }
            finally
            {
                if (!committed) candidate?.Dispose();
            }
            if (candidate != null)
            {
                Session.Dispose();
                Session = candidate;
            }
            ActiveId = id;
            waiting = null;
            UpdatePhase();
            Revision++;
            return true;
        }

        private void UpdatePhase()
        {
            Phase = ServicePhase.Serving;
            // Even the last turn remains a Result until the host acknowledges its final page.
            if (Session.State == PlayState.Finished)
            {
                Pending = new ServiceReceiptV2(ActiveId.Value, Session);
                Phase = ServicePhase.Checkout;
            }
        }

        public ServiceReceiptV2 Settle(Guid id)
        {
            if (disposed || ReloadRequired) return null;
            if (receipts.TryGetValue(id, out var recorded)) return recorded;
            if (Phase != ServicePhase.Checkout || ActiveId != id || Pending?.Id != id) return null;
            var receipt = Pending;
            try { store?.Commit(id, Session, guests[nextCustomer].character_id, true); }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                RecordFailure(ex);
                return null;
            }
            SaveError = null;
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
            source.Dispose();
            Session.Dispose();
        }
    }
}
